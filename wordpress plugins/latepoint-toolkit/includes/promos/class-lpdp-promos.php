<?php
/**
 * Promo links: a discount code that arrives through a link (and so a QR code)
 * instead of being typed at checkout.
 *
 * Flow: the link https://site/book/?lp_promo=CODE stores the code in a cookie.
 * While the cookie holds a valid promo, LatePoint's service price filters return
 * the discounted amount, so the price shown, the cart total and the amount
 * charged all agree. LatePoint saves the price on the order, so the discount
 * cannot change afterwards. Each created order is logged against the promo.
 *
 * Only uses LatePoint's free public hooks (verified against LatePoint 5.x):
 *   - latepoint_full_amount_for_service     (booking, cart and charge amount)
 *   - latepoint_deposit_amount_for_service  (deposit never above the new price)
 *   - latepoint_booking_form_display_service_price (label on the service tile)
 *   - latepoint_order_created               (usage log)
 */

if ( ! defined( 'ABSPATH' ) ) {
	exit;
}

class LPDP_Promos {

	const DB_VERSION = '2';
	const PARAM      = 'lp_promo';
	const COOKIE     = 'lpdp_promo';

	/** @var object|null|false Promo resolved for this request (false = not looked up yet). */
	private static $active = false;

	public static function promos_table() {
		global $wpdb;
		return $wpdb->prefix . 'lpdp_promos';
	}

	public static function uses_table() {
		global $wpdb;
		return $wpdb->prefix . 'lpdp_promo_uses';
	}

	public static function install() {
		global $wpdb;
		require_once ABSPATH . 'wp-admin/includes/upgrade.php';
		$charset = $wpdb->get_charset_collate();

		dbDelta( 'CREATE TABLE ' . self::promos_table() . " (
			id bigint(20) unsigned NOT NULL AUTO_INCREMENT,
			code varchar(40) NOT NULL,
			type varchar(10) NOT NULL DEFAULT 'percent',
			value decimal(10,2) NOT NULL DEFAULT 0,
			service_id bigint(20) unsigned NOT NULL DEFAULT 0,
			starts_at datetime DEFAULT NULL,
			expires_at datetime DEFAULT NULL,
			max_uses int(10) unsigned NOT NULL DEFAULT 0,
			uses int(10) unsigned NOT NULL DEFAULT 0,
			active tinyint(1) NOT NULL DEFAULT 1,
			note varchar(255) NOT NULL DEFAULT '',
			created_at datetime NOT NULL,
			PRIMARY KEY  (id),
			UNIQUE KEY code (code)
		) $charset;" );

		dbDelta( 'CREATE TABLE ' . self::uses_table() . " (
			id bigint(20) unsigned NOT NULL AUTO_INCREMENT,
			promo_id bigint(20) unsigned NOT NULL,
			order_id bigint(20) unsigned NOT NULL,
			created_at datetime NOT NULL,
			PRIMARY KEY  (id),
			UNIQUE KEY order_id (order_id),
			KEY promo_id (promo_id)
		) $charset;" );

		update_option( 'lpdp_db_version', self::DB_VERSION );
	}

	public static function maybe_upgrade() {
		$old = get_option( 'lpdp_db_version' );
		if ( $old !== self::DB_VERSION ) {
			self::install();
			if ( '1' === $old ) {
				// Version 1 stored the expiry as a date: keep it valid through the end of that day.
				global $wpdb;
				$wpdb->query( 'UPDATE ' . self::promos_table() . " SET expires_at = CONCAT(DATE(expires_at), ' 23:59:59') WHERE expires_at IS NOT NULL" );
			}
		}
	}

	/** Accepts 2026-12-31T18:30 (datetime-local) or 2026-12-31 18:30[:00]; returns 'Y-m-d H:i:s' or null. */
	public static function parse_datetime( $value ) {
		if ( ! preg_match( '/^(\d{4}-\d{2}-\d{2})[T ](\d{2}:\d{2})(?::(\d{2}))?$/', trim( (string) $value ), $m ) ) {
			return null;
		}
		return $m[1] . ' ' . $m[2] . ':' . ( isset( $m[3] ) ? $m[3] : '00' );
	}

	/* ---------------------------------------------------------------
	 * Storage
	 * ------------------------------------------------------------- */

	public static function normalize_code( $code ) {
		return strtoupper( preg_replace( '/[^0-9A-Za-z_-]/', '', (string) $code ) );
	}

	public static function find_by_code( $code ) {
		global $wpdb;
		$code = self::normalize_code( $code );
		if ( '' === $code ) {
			return null;
		}
		return $wpdb->get_row( $wpdb->prepare( 'SELECT * FROM ' . self::promos_table() . ' WHERE code = %s', $code ) );
	}

	public static function find( $id ) {
		global $wpdb;
		return $wpdb->get_row( $wpdb->prepare( 'SELECT * FROM ' . self::promos_table() . ' WHERE id = %d', (int) $id ) );
	}

	public static function all() {
		global $wpdb;
		return $wpdb->get_results( 'SELECT * FROM ' . self::promos_table() . ' ORDER BY id DESC LIMIT 500' );
	}

	/**
	 * @return int|WP_Error New promo id.
	 */
	public static function create( $code, $type, $value, $service_id = 0, $starts_at = '', $expires_at = '', $max_uses = 0, $note = '' ) {
		global $wpdb;
		$type  = 'fixed' === $type ? 'fixed' : 'percent';
		$value = round( (float) $value, 2 );
		if ( $value <= 0 ) {
			return new WP_Error( 'lpdp_value', __( 'The discount must be greater than zero.', 'lpsp' ) );
		}
		if ( 'percent' === $type && $value > 100 ) {
			return new WP_Error( 'lpdp_value', __( 'A percent discount cannot be above 100.', 'lpsp' ) );
		}
		$code = self::normalize_code( $code );
		if ( strlen( $code ) < 3 || strlen( $code ) > 40 ) {
			return new WP_Error( 'lpdp_code', __( 'The code must be 3 to 40 characters (letters, digits, - and _).', 'lpsp' ) );
		}
		if ( self::find_by_code( $code ) ) {
			return new WP_Error( 'lpdp_code_exists', __( 'That promo code already exists.', 'lpsp' ) );
		}
		$starts_at  = self::parse_datetime( $starts_at );
		$expires_at = self::parse_datetime( $expires_at );
		if ( $starts_at && $expires_at && $expires_at <= $starts_at ) {
			return new WP_Error( 'lpdp_dates', __( 'The end must be after the start.', 'lpsp' ) );
		}

		$ok = $wpdb->insert(
			self::promos_table(),
			array(
				'code'       => $code,
				'type'       => $type,
				'value'      => number_format( $value, 2, '.', '' ),
				'service_id' => max( 0, (int) $service_id ),
				'starts_at'  => $starts_at,
				'expires_at' => $expires_at,
				'max_uses'   => max( 0, (int) $max_uses ),
				'note'       => mb_substr( sanitize_text_field( $note ), 0, 255 ),
				'created_at' => current_time( 'mysql' ),
			)
		);
		return $ok ? (int) $wpdb->insert_id : new WP_Error( 'lpdp_db', __( 'Could not save the promo.', 'lpsp' ) );
	}

	public static function set_active( $id, $active ) {
		global $wpdb;
		return false !== $wpdb->update( self::promos_table(), array( 'active' => $active ? 1 : 0 ), array( 'id' => (int) $id ) );
	}

	public static function delete( $id ) {
		global $wpdb;
		return (bool) $wpdb->delete( self::promos_table(), array( 'id' => (int) $id ) );
	}

	/** Why a promo cannot be used right now, or '' when it is usable. */
	public static function problem( $promo ) {
		if ( ! $promo ) {
			return 'missing';
		}
		if ( ! (int) $promo->active ) {
			return 'inactive';
		}
		if ( ! empty( $promo->starts_at ) && $promo->starts_at > current_time( 'Y-m-d H:i:s' ) ) {
			return 'not_started';
		}
		if ( ! empty( $promo->expires_at ) && $promo->expires_at < current_time( 'Y-m-d H:i:s' ) ) {
			return 'expired';
		}
		if ( (int) $promo->max_uses > 0 && (int) $promo->uses >= (int) $promo->max_uses ) {
			return 'used_up';
		}
		return '';
	}

	/* ---------------------------------------------------------------
	 * Link and cookie
	 * ------------------------------------------------------------- */

	public static function booking_url() {
		$url = trim( (string) get_option( 'lpdp_booking_url', '' ) );
		return '' !== $url ? $url : home_url( '/' );
	}

	/**
	 * Link for a promo. The service comes from the promo, not from the booking URL:
	 * a promo tied to one service sets selected_service itself (replacing any value
	 * in the booking URL), an all-services promo leaves the booking URL as typed.
	 */
	public static function link_for( $promo ) {
		$args = array( self::PARAM => rawurlencode( $promo->code ) );
		if ( (int) $promo->service_id > 0 ) {
			$args['selected_service'] = (int) $promo->service_id;
		}
		return add_query_arg( $args, self::booking_url() );
	}

	/** Store the promo from ?lp_promo=CODE in a cookie (init, before output). */
	public static function capture_from_link() {
		if ( empty( $_GET[ self::PARAM ] ) || wp_doing_ajax() || headers_sent() ) {
			return;
		}
		$code  = self::normalize_code( sanitize_text_field( wp_unslash( $_GET[ self::PARAM ] ) ) );
		$promo = self::find_by_code( $code );
		if ( $promo && '' === self::problem( $promo ) ) {
			setcookie( self::COOKIE, $code, time() + DAY_IN_SECONDS, COOKIEPATH ? COOKIEPATH : '/', COOKIE_DOMAIN, is_ssl(), true );
			$_COOKIE[ self::COOKIE ] = $code;
			self::$active           = false;
		}
	}

	/** The promo the visitor holds and that is still usable, or null. */
	public static function active_promo() {
		if ( false !== self::$active ) {
			return self::$active;
		}
		self::$active = null;
		// Admin screens (not AJAX) never get a discount, so stored admin views stay at list price.
		if ( is_admin() && ! wp_doing_ajax() ) {
			return null;
		}
		if ( empty( $_COOKIE[ self::COOKIE ] ) ) {
			return null;
		}
		$promo = self::find_by_code( sanitize_text_field( wp_unslash( $_COOKIE[ self::COOKIE ] ) ) );
		if ( $promo && '' === self::problem( $promo ) ) {
			self::$active = $promo;
		}
		return self::$active;
	}

	/* ---------------------------------------------------------------
	 * Pricing
	 * ------------------------------------------------------------- */

	public static function applies_to_service( $promo, $service_id ) {
		return $promo && ( 0 === (int) $promo->service_id || (int) $promo->service_id === (int) $service_id );
	}

	public static function discounted( $amount, $promo ) {
		$amount = (float) $amount;
		if ( 'fixed' === $promo->type ) {
			$new = $amount - (float) $promo->value;
		} else {
			$new = $amount * ( 1 - (float) $promo->value / 100 );
		}
		return round( max( 0, $new ), 2 );
	}

	/** Filter: latepoint_full_amount_for_service( $amount, $booking ). */
	public static function filter_full_amount( $amount, $booking ) {
		$promo = self::active_promo();
		if ( ! $promo || ! is_object( $booking ) || ! self::applies_to_service( $promo, $booking->service_id ) ) {
			return $amount;
		}
		return self::discounted( $amount, $promo );
	}

	/** Filter: latepoint_deposit_amount_for_service( $amount, $booking ). */
	public static function filter_deposit_amount( $amount, $booking ) {
		$promo = self::active_promo();
		if ( ! $promo || ! is_object( $booking ) || ! self::applies_to_service( $promo, $booking->service_id ) ) {
			return $amount;
		}
		// The full amount filter above already returns the discounted price here.
		$full = OsBookingHelper::calculate_full_amount_for_service( $booking );
		return min( (float) $amount, (float) $full );
	}

	/** Filter: latepoint_booking_form_display_service_price( $text, $service ). */
	public static function filter_display_price( $text, $service ) {
		$promo = self::active_promo();
		if ( ! $promo || ! is_object( $service ) || ! self::applies_to_service( $promo, $service->id ) || (float) $service->price_min <= 0 ) {
			return $text;
		}
		$new = self::discounted( $service->price_min, $promo );
		/* translators: 1: discounted price, 2: normal price */
		return sprintf( __( '%1$s (instead of %2$s)', 'lpsp' ), OsMoneyHelper::format_price( $new ), $text );
	}

	/** Action: latepoint_order_created( $order ). Counts the use once per order. */
	public static function log_use( $order ) {
		global $wpdb;
		$promo = self::active_promo();
		if ( ! $promo || ! is_object( $order ) || empty( $order->id ) ) {
			return;
		}
		$logged = $wpdb->insert(
			self::uses_table(),
			array(
				'promo_id'   => (int) $promo->id,
				'order_id'   => (int) $order->id,
				'created_at' => current_time( 'mysql' ),
			)
		);
		if ( $logged ) {
			$wpdb->query( $wpdb->prepare( 'UPDATE ' . self::promos_table() . ' SET uses = uses + 1 WHERE id = %d', (int) $promo->id ) );
		}
	}

	public static function register_hooks() {
		add_action( 'init', array( __CLASS__, 'capture_from_link' ), 1 );
		add_filter( 'latepoint_full_amount_for_service', array( __CLASS__, 'filter_full_amount' ), 20, 2 );
		add_filter( 'latepoint_deposit_amount_for_service', array( __CLASS__, 'filter_deposit_amount' ), 20, 2 );
		add_filter( 'latepoint_booking_form_display_service_price', array( __CLASS__, 'filter_display_price' ), 20, 2 );
		add_action( 'latepoint_order_created', array( __CLASS__, 'log_use' ), 20, 1 );
	}
}
