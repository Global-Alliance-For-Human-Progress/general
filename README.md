# general

General repo for hosting useful tools and scripts.

## Directory Structure

```
├── tamper_monkey/          # Userscripts for browser automation
├── powershell_windows/     # Windows PowerShell utilities
├── .github/workflows/      # GitHub Actions workflows
└── README.md
```

## Windows utilities

- **powershell_windows/hacker_lock/** - Hacker Lock, a live hacking screensaver (Matrix rain, fake terminal, Person of Interest touches). Ctrl+Alt+H.
- **powershell_windows/charge_lock/** - Charge Lock, the electric car version: a map of Switzerland with Ampeco, Chargebee and Odoo, plus Person of Interest and hacking. Ctrl+Alt+E.
- **powershell_windows/screensaver_core/** - The shared engine for both (scenes per display, glitches, radar, oscilloscope, hex wall, lock switch, headless test mode).

## Tamper Monkey Scripts

Browser userscripts for enhanced productivity, grouped into one folder per application:

- **ampeco/** - SSO auto-login for the Ampeco admin (generic template; the site-specific copy is gitignored)
- **chatgpt/** - Enter sends, Shift+Enter creates newlines
- **claude/** - Claude usage tracker with dynamic colors
- **facebook/**, **instagram/**, **tiktok/**, **youtube/** - Auto-unmute, background play, loop and bug fixes
- **general/** - Scripts that apply to any site (universal dark mode)
- **github/** - GHE SSO auto-continue (generic template; the site-specific copy is gitignored)
- **jira/** - Removes height constraints on the Team Workload gadget
- **linkedin/** - Unfollow all
- **odoo/** - Debug mode and search focus fix
- **outlook/** - Block sender button for the Outlook Junk Email folder
- **reddit/** - Modmail turbo scroll
- **render/** - Billing usage tracker with dynamic colors
- **whatsapp/** - Keeps WhatsApp Web synced while its tab is in the background
- **rexx/** - Translates the French rexx portal texts to English and keeps the session alive so you stay logged in
- **revolut/** - Marks the highest point of the Revolut analytics charts (e.g. Total wealth) and shows its amount
- **swisscom/** - Mobile data usage tracker with ideal-pace bar and dynamic colors
- **turso/** - Database usage percentage badges

## PowerShell Windows

Windows system utilities:

- **UpdatePowerShell.ps1** - Automatically checks for and installs the latest PowerShell version on system startup. Throttles checks to once every 2 days to avoid excessive restarts. Requires admin privileges.
