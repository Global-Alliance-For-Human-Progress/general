// ==UserScript==
// @name         rexx Keep Session Alive and English Translation
// @namespace    https://energie360.rexx-systems.com/
// @version      2027.01.01.1
// @description  Translates the French rexx portal texts to English, keeps the session alive (periodic authenticated request plus simulated activity) and, if the session expires, redirects to the portal main page so single sign-on logs you back in
// @match        https://energie360.rexx-systems.com/portal/*
// @run-at       document-idle
// @grant        none
// @homepageURL  https://github.com/Global-Alliance-For-Human-Progress/general/tree/main/tamper_monkey/rexx
// @supportURL   https://github.com/Global-Alliance-For-Human-Progress/general/issues
// @downloadURL  https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/rexx/rexx.user.js
// @updateURL    https://raw.githubusercontent.com/Global-Alliance-For-Human-Progress/general/main/tamper_monkey/rexx/rexx.user.js
// ==/UserScript==

(function () {
  'use strict';

  const PING_URL = '/portal/main.php';
  const MAIN_URL = '/portal/main.php'; // server adds a fresh mttoken after (re)login
  const INTERVAL_MS = 4 * 60 * 1000; // well below typical 15-30 min idle timeouts
  const TAG = '[rexx keep-alive]';

  // ---- French to English translation -------------------------------------------------
  // Whole-text matches only (case, accents, extra spaces and the apostrophe type are
  // ignored). Add new pairs here whenever a French text shows up untranslated.
  const TRANSLATIONS = {
    // time overview portlet
    'Heurs de consigne': 'Target hours',
    'Heures de consigne': 'Target hours',
    'Contrat': 'Contract',
    'Année précédente': 'Previous year',
    'Total cible horaire': 'Total target hours',
    'Heures réelles': 'Actual hours',
    'Heures Différence Total': 'Total hours difference',
    "Solde d'heures": 'Hours balance',
    "Aujourd'hui": 'Today',
    'Heures de travail': 'Working hours',
    // absences overview and detail portlets
    'Aperçu': 'Overview',
    'Synthèse détaillée des absences/Enregistrements spéciaux': 'Detailed summary of absences/special bookings',
    'Droit actuel': 'Current entitlement',
    'Congés restants': 'Remaining leave',
    'Total des droits': 'Total entitlement',
    'Remarque (Droit)': 'Note (entitlement)',
    'Remarque': 'Note',
    'Pris': 'Taken',
    'Approuvé': 'Approved',
    'Planifiés': 'Planned',
    'Planifié': 'Planned',
    'Prévu': 'Planned',
    'Réservé': 'Booked',
    'Année actuelle': 'Current year',
    'Restant': 'Remaining',
    'Maladies': 'Sickness',
    'Maladie': 'Sickness',
    'Somme de tous les types de réservations maladie': 'Sum of all sickness booking types',
    'Congé exceptionnel': 'Special leave',
    "Congé pour l'autre parent": 'Leave for the other parent',
    "Total de toutes les absences de ce type dans l'exercice en cours.": 'Total of all absences of this type in the current fiscal year.',
    'Jour': 'Day',
    'Jours': 'Days',
    'Continuer': 'Continue',
    // common portal terms
    'Accueil': 'Home',
    'Vacances': 'Vacation',
    'Congés': 'Leave',
    'Absences': 'Absences',
    'Absence': 'Absence',
    'Saisie du temps': 'Time tracking',
    'Gestion du temps': 'Time management',
    'Temps de travail': 'Working time',
    'Heures supplémentaires': 'Overtime',
    'Solde de vacances': 'Vacation balance',
    'Jours de vacances': 'Vacation days',
    'Demande': 'Request',
    'Demandes': 'Requests',
    'Demande de congé': 'Leave request',
    'Mes données': 'My data',
    'Mon profil': 'My profile',
    'Profil': 'Profile',
    'Documents': 'Documents',
    'Fiche de salaire': 'Payslip',
    'Fiches de salaire': 'Payslips',
    'Formation': 'Training',
    'Formations': 'Training courses',
    'Calendrier': 'Calendar',
    'Équipe': 'Team',
    'Collaborateurs': 'Employees',
    'Tâches': 'Tasks',
    'Notifications': 'Notifications',
    'Rechercher': 'Search',
    'Recherche': 'Search',
    'Enregistrer': 'Save',
    'Annuler': 'Cancel',
    'Valider': 'Confirm',
    'Supprimer': 'Delete',
    'Modifier': 'Edit',
    'Ajouter': 'Add',
    'Fermer': 'Close',
    'Envoyer': 'Send',
    'Retour': 'Back',
    'Suivant': 'Next',
    'Précédent': 'Previous',
    'Aujourd’hui': 'Today',
    'Déconnexion': 'Log out',
    'Se déconnecter': 'Log out',
    'Connexion': 'Log in',
    'Paramètres': 'Settings',
    'Aide': 'Help',
    'Oui': 'Yes',
    'Non': 'No',
    'Lundi': 'Monday',
    'Mardi': 'Tuesday',
    'Mercredi': 'Wednesday',
    'Jeudi': 'Thursday',
    'Vendredi': 'Friday',
    'Samedi': 'Saturday',
    'Dimanche': 'Sunday',
    'Janvier': 'January',
    'Février': 'February',
    'Mars': 'March',
    'Avril': 'April',
    'Mai': 'May',
    'Juin': 'June',
    'Juillet': 'July',
    'Août': 'August',
    'Septembre': 'September',
    'Octobre': 'October',
    'Novembre': 'November',
    'Décembre': 'December',
  };

  // Texts that mix a label or a number with French words (chart descriptions, tooltips).
  const PATTERNS = [
    [/^(\s*)Congés restants:/, '$1Remaining leave:'],
    [/^(\s*)Pris\/Approuvé\/Prévu:/, '$1Taken/Approved/Planned:'],
    [/(\d[\d.,']*)(\s+)Jours?\b/g, (m, n, sp) => {
      const v = parseFloat(n.replace(',', '.'));
      return n + sp + (v >= 0.5 && v <= 1 ? 'day' : 'days');
    }],
  ];

  // Backslashes are dropped because the portal sometimes leaks one (l\'autre).
  const norm = (t) => t.replace(/\\/g, '').replace(/[’‘`´]/g, "'").replace(/\s+/g, ' ').trim().toLowerCase();
  const DICT = new Map(Object.keys(TRANSLATIONS).map((k) => [norm(k), TRANSLATIONS[k]]));
  const SKIP_TAGS = new Set(['SCRIPT', 'STYLE', 'TEXTAREA', 'INPUT', 'NOSCRIPT', 'CODE', 'PRE']);
  const ATTRS = ['title', 'placeholder', 'alt', 'aria-label'];

  function translateText(text) {
    const en = DICT.get(norm(text));
    if (en !== undefined) {
      const lead = text.match(/^\s*/)[0];
      const trail = text.match(/\s*$/)[0];
      return lead + en + trail;
    }
    let out = text;
    PATTERNS.forEach(([re, rep]) => { out = out.replace(re, rep); });
    return out !== text ? out : null;
  }

  function translateNode(root) {
    if (!root) return;
    if (root.nodeType === Node.TEXT_NODE) {
      const out = translateText(root.nodeValue);
      if (out !== null && out !== root.nodeValue) root.nodeValue = out;
      return;
    }
    if (root.nodeType !== Node.ELEMENT_NODE || SKIP_TAGS.has(root.tagName)) return;
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT, {
      acceptNode: (n) => (n.nodeType === Node.ELEMENT_NODE && SKIP_TAGS.has(n.tagName)
        ? NodeFilter.FILTER_REJECT
        : NodeFilter.FILTER_ACCEPT),
    });
    const visit = (n) => {
      if (n.nodeType === Node.TEXT_NODE) {
        const out = translateText(n.nodeValue);
        if (out !== null && out !== n.nodeValue) n.nodeValue = out;
      } else {
        ATTRS.forEach((a) => {
          const v = n.getAttribute(a);
          if (!v) return;
          const out = translateText(v);
          if (out !== null && out !== v) n.setAttribute(a, out);
        });
      }
    };
    visit(root);
    while (walker.nextNode()) visit(walker.currentNode);
  }

  function startTranslation() {
    const pending = new Set();
    let queued = false;
    const flush = () => {
      queued = false;
      const nodes = Array.from(pending);
      pending.clear();
      nodes.forEach((n) => { if (n.isConnected) translateNode(n); });
    };
    const enqueue = (n) => {
      pending.add(n);
      if (!queued) { queued = true; requestAnimationFrame(flush); }
    };
    new MutationObserver((mutations) => {
      for (const m of mutations) {
        if (m.type === 'childList') m.addedNodes.forEach(enqueue);
        else if (m.type === 'characterData') enqueue(m.target);
        else if (m.type === 'attributes') enqueue(m.target);
      }
    }).observe(document.documentElement, {
      childList: true,
      subtree: true,
      characterData: true,
      attributes: true,
      attributeFilter: ATTRS,
    });
    translateNode(document.body);
  }

  startTranslation();

  // Simulate user activity so client-side idle timers reset.
  function simulateActivity() {
    ['mousemove', 'keydown'].forEach((type) => {
      try {
        const ev = type === 'mousemove'
          ? new MouseEvent(type, { bubbles: true, clientX: 1, clientY: 1 })
          : new KeyboardEvent(type, { bubbles: true, key: 'Shift' });
        document.dispatchEvent(ev);
      } catch (e) { /* ignore */ }
    });
  }

  // Go to main.php so rexx re-authenticates (SSO) and issues a new mttoken.
  // Guarded so a login that really needs credentials does not cause a redirect loop.
  function redirectToMain() {
    const last = Number(sessionStorage.getItem('rexxKeepAliveRedirect') || 0);
    if (Date.now() - last < 60 * 1000) return;
    sessionStorage.setItem('rexxKeepAliveRedirect', String(Date.now()));
    location.href = MAIN_URL;
  }

  // Already on a login page (e.g. after a night away): try the main page right away.
  if (document.querySelector('input[type="password"]')) redirectToMain();

  // Authenticated request that refreshes the server-side session.
  async function ping() {
    simulateActivity();
    try {
      const res = await fetch(PING_URL, { credentials: 'same-origin', cache: 'no-store' });
      const text = await res.text();
      const loggedOut = /type=["']password["']/i.test(text) || /[?&]login/i.test(res.url);
      if (loggedOut) {
        console.warn(TAG, 'session already expired, redirecting to the portal main page');
        redirectToMain();
      } else {
        console.debug(TAG, 'session refreshed', new Date().toLocaleTimeString());
      }
    } catch (e) {
      console.warn(TAG, 'ping failed', e);
    }
  }

  // Worker timer: not throttled in background tabs like setInterval is.
  function schedule() {
    try {
      const src = 'setInterval(function(){postMessage(1)},' + INTERVAL_MS + ')';
      const worker = new Worker(URL.createObjectURL(new Blob([src], { type: 'text/javascript' })));
      worker.onmessage = ping;
    } catch (e) {
      setInterval(ping, INTERVAL_MS);
    }
  }

  schedule();

  // Refresh right away when you return to the tab after a long absence.
  document.addEventListener('visibilitychange', () => {
    if (!document.hidden) ping();
  });
})();
