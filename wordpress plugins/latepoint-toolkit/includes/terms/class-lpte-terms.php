<?php
/**
 * Terms checkbox: a required "I accept the terms / injury waiver" checkbox on the contact
 * step of the LatePoint booking form, with a settings page (LatePoint Toolkit > Terms checkbox).
 *
 * Uses only LatePoint's public hooks (verified against LatePoint 5.7.12):
 *   - latepoint_booking_steps_contact_after   (render the checkbox in the contact step)
 *   - latepoint_process_step                  (block the step server-side when not ticked,
 *                                              record the acceptance on the customer)
 *   - latepoint_booking_created               (copy the acceptance onto each booking)
 *
 * The acceptance record (time, the exact wording, the terms link) is kept as customer meta
 * "lpte_accepted" and booking meta "lpte_accepted", so there is proof of what was agreed.
 * No IP address is stored on purpose.
 */

if ( ! defined( 'ABSPATH' ) ) {
	exit;
}

class LPTE_Terms {

	const SLUG     = 'lpte-settings';
	const META_KEY = 'lpte_accepted';
	const FIELD    = 'lpte_accept';

	public function __construct() {
		add_action( 'admin_menu', array( $this, 'register_menu' ) );
		add_action( 'admin_init', array( $this, 'handle_actions' ) );
	}

	/** Booking-form hooks, wired only when LatePoint is active. */
	public static function register_hooks() {
		add_action( 'latepoint_booking_steps_contact_after', array( __CLASS__, 'render_checkbox' ), 20, 2 );
		add_action( 'latepoint_process_step', array( __CLASS__, 'enforce' ), 5, 3 );
		add_action( 'latepoint_process_step', array( __CLASS__, 'record' ), 20, 3 );
		add_action( 'latepoint_booking_created', array( __CLASS__, 'copy_to_booking' ), 20, 1 );
	}

	/* ---------- options ---------- */

	public static function defaults() {
		return array(
			'enabled'   => '0',
			'label'     => 'I have read and accept the {terms}, and I understand that taking part in sport involves a risk of injury.',
			'link_text' => 'terms and conditions',
			'url'       => '',
			'error'     => 'Please tick the box to accept the terms and conditions before continuing.',
		);
	}

	public static function get( $key ) {
		$defaults = self::defaults();
		return get_option( 'lpte_' . $key, isset( $defaults[ $key ] ) ? $defaults[ $key ] : '' );
	}

	public static function is_enabled() {
		return '1' === self::get( 'enabled' );
	}

	/** Label as safe HTML: escaped text, with {terms} replaced by a link when a URL is set. */
	public static function label_html() {
		$label = esc_html( (string) self::get( 'label' ) );
		$url   = trim( (string) self::get( 'url' ) );
		$text  = esc_html( (string) self::get( 'link_text' ) );
		if ( '' !== $url ) {
			$link = '<a href="' . esc_url( $url ) . '" target="_blank" rel="noopener noreferrer">' . $text . '</a>';
		} else {
			$link = $text;
		}
		return str_replace( '{terms}', $link, $label );
	}

	/** The wording exactly as the customer saw it, as plain text, for the record. */
	public static function label_plain() {
		$text = str_replace( '{terms}', (string) self::get( 'link_text' ), (string) self::get( 'label' ) );
		return trim( $text );
	}

	/* ---------- booking form ---------- */

	public static function render_checkbox( $customer = null, $booking = null ) {
		if ( ! self::is_enabled() ) {
			return;
		}
		?>
		<div class="os-row">
			<div class="os-col-12">
				<div class="os-form-group os-form-checkbox-group lpte-terms">
					<label style="display:flex;gap:8px;align-items:flex-start;cursor:pointer;">
						<input type="checkbox" name="<?php echo esc_attr( self::FIELD ); ?>" value="1" style="margin-top:3px;flex:none;">
						<span><?php echo wp_kses( self::label_html(), array( 'a' => array( 'href' => true, 'target' => true, 'rel' => true ) ) ); ?></span>
					</label>
				</div>
			</div>
		</div>
		<?php
	}

	/** Runs before LatePoint processes the contact step: refuse when the box is not ticked. */
	public static function enforce( $step_code, $booking_object = null, $params = array() ) {
		if ( 'customer' !== $step_code || ! self::is_enabled() ) {
			return;
		}
		if ( ! empty( $params[ self::FIELD ] ) ) {
			return;
		}
		wp_send_json(
			array(
				'status'  => defined( 'LATEPOINT_STATUS_ERROR' ) ? LATEPOINT_STATUS_ERROR : 'error',
				'message' => (string) self::get( 'error' ),
			)
		);
	}

	/** After LatePoint saved the customer: remember what they accepted and when. */
	public static function record( $step_code, $booking_object = null, $params = array() ) {
		if ( 'customer' !== $step_code || ! self::is_enabled() || empty( $params[ self::FIELD ] ) ) {
			return;
		}
		if ( ! is_object( $booking_object ) || empty( $booking_object->customer_id ) || ! class_exists( 'OsCustomerModel' ) ) {
			return;
		}
		$customer = new OsCustomerModel( $booking_object->customer_id );
		if ( $customer->is_new_record() ) {
			return;
		}
		$customer->save_meta_by_key(
			self::META_KEY,
			wp_json_encode(
				array(
					'at'   => gmdate( 'c' ),
					'text' => self::label_plain(),
					'url'  => esc_url_raw( (string) self::get( 'url' ) ),
				)
			)
		);
	}

	/** Copy the customer's latest acceptance onto the booking that was just created. */
	public static function copy_to_booking( $booking ) {
		if ( ! self::is_enabled() || ! is_object( $booking ) || empty( $booking->customer_id ) || ! class_exists( 'OsCustomerModel' ) ) {
			return;
		}
		$customer = new OsCustomerModel( $booking->customer_id );
		$record   = $customer->get_meta_by_key( self::META_KEY, '' );
		if ( $record ) {
			$booking->save_meta_by_key( self::META_KEY, $record );
		}
	}

	/* ---------- admin ---------- */

	public static function page_url( $args = array() ) {
		return add_query_arg( array_merge( array( 'page' => self::SLUG ), $args ), admin_url( 'admin.php' ) );
	}

	public function register_menu() {
		add_submenu_page(
			LPICS_SETTINGS_SLUG,
			__( 'LatePoint Terms checkbox', 'lpsp' ),
			__( 'Terms checkbox', 'lpsp' ),
			'manage_options',
			self::SLUG,
			array( $this, 'render' )
		);
	}

	private function post( $key ) {
		return isset( $_POST[ $key ] ) ? sanitize_text_field( wp_unslash( $_POST[ $key ] ) ) : '';
	}

	public function handle_actions() {
		if ( empty( $_POST['lpte_action'] ) || ! current_user_can( 'manage_options' ) ) {
			return;
		}
		check_admin_referer( 'lpte_admin' );
		if ( 'save' !== sanitize_key( wp_unslash( $_POST['lpte_action'] ) ) ) {
			return;
		}
		$defaults = self::defaults();
		$label    = $this->post( 'label' );
		$link     = $this->post( 'link_text' );
		$error    = $this->post( 'error' );
		update_option( 'lpte_enabled', isset( $_POST['enabled'] ) ? '1' : '0' );
		update_option( 'lpte_label', '' !== $label ? $label : $defaults['label'] );
		update_option( 'lpte_link_text', '' !== $link ? $link : $defaults['link_text'] );
		update_option( 'lpte_url', esc_url_raw( $this->post( 'url' ) ) );
		update_option( 'lpte_error', '' !== $error ? $error : $defaults['error'] );
		wp_safe_redirect( self::page_url( array( 'lpte_msg' => 'saved' ) ) );
		exit;
	}

	/** Latest acceptances, read straight from the booking meta table. */
	private function recent_acceptances( $limit = 20 ) {
		global $wpdb;
		if ( ! defined( 'LATEPOINT_TABLE_BOOKING_META' ) || ! defined( 'LATEPOINT_TABLE_BOOKINGS' ) || ! defined( 'LATEPOINT_TABLE_CUSTOMERS' ) ) {
			return array();
		}
		// phpcs:disable WordPress.DB.PreparedSQL.InterpolatedNotPrepared -- table names are constants.
		return (array) $wpdb->get_results(
			$wpdb->prepare(
				'SELECT m.object_id AS booking_id, m.meta_value AS record, b.start_date, b.start_time, c.first_name, c.last_name, c.email
				 FROM ' . LATEPOINT_TABLE_BOOKING_META . ' m
				 LEFT JOIN ' . LATEPOINT_TABLE_BOOKINGS . ' b ON b.id = m.object_id
				 LEFT JOIN ' . LATEPOINT_TABLE_CUSTOMERS . ' c ON c.id = b.customer_id
				 WHERE m.meta_key = %s ORDER BY m.id DESC LIMIT %d',
				self::META_KEY,
				(int) $limit
			)
		);
		// phpcs:enable
	}

	public function render() {
		if ( ! current_user_can( 'manage_options' ) ) {
			return;
		}
		$saved = isset( $_GET['lpte_msg'] ) && 'saved' === sanitize_key( wp_unslash( $_GET['lpte_msg'] ) );
		?>
		<div class="wrap">
			<h1><?php esc_html_e( 'LatePoint Terms checkbox', 'lpsp' ); ?></h1>
			<?php if ( $saved ) : ?>
				<div class="notice notice-success is-dismissible"><p><?php esc_html_e( 'Saved.', 'lpsp' ); ?></p></div>
			<?php endif; ?>
			<p class="description" style="max-width:800px">
				<?php esc_html_e( 'Adds a required checkbox to the contact step of the booking form. The customer cannot continue until it is ticked. Each booking stores the time of acceptance and the exact wording the customer agreed to. This is a tool, not legal advice: have your terms and the wording checked for your situation.', 'lpsp' ); ?>
			</p>
			<form method="post">
				<?php wp_nonce_field( 'lpte_admin' ); ?>
				<input type="hidden" name="lpte_action" value="save">
				<table class="form-table" role="presentation">
					<tr>
						<th scope="row"><?php esc_html_e( 'Require the checkbox', 'lpsp' ); ?></th>
						<td><label><input type="checkbox" name="enabled" value="1" <?php checked( self::is_enabled() ); ?>> <?php esc_html_e( 'Enabled', 'lpsp' ); ?></label></td>
					</tr>
					<tr>
						<th scope="row"><label for="lpte_label"><?php esc_html_e( 'Checkbox text', 'lpsp' ); ?></label></th>
						<td>
							<textarea id="lpte_label" name="label" rows="3" class="large-text"><?php echo esc_textarea( self::get( 'label' ) ); ?></textarea>
							<p class="description"><?php esc_html_e( 'Plain text. {terms} becomes the link below (or plain text if no link address is set).', 'lpsp' ); ?></p>
						</td>
					</tr>
					<tr>
						<th scope="row"><label for="lpte_link_text"><?php esc_html_e( 'Link text', 'lpsp' ); ?></label></th>
						<td><input type="text" id="lpte_link_text" name="link_text" value="<?php echo esc_attr( self::get( 'link_text' ) ); ?>" class="regular-text"></td>
					</tr>
					<tr>
						<th scope="row"><label for="lpte_url"><?php esc_html_e( 'Terms page address', 'lpsp' ); ?></label></th>
						<td><input type="url" id="lpte_url" name="url" value="<?php echo esc_attr( self::get( 'url' ) ); ?>" class="regular-text" placeholder="https://example.com/terms/"></td>
					</tr>
					<tr>
						<th scope="row"><label for="lpte_error"><?php esc_html_e( 'Message when not ticked', 'lpsp' ); ?></label></th>
						<td><input type="text" id="lpte_error" name="error" value="<?php echo esc_attr( self::get( 'error' ) ); ?>" class="large-text"></td>
					</tr>
				</table>
				<?php submit_button( __( 'Save', 'lpsp' ) ); ?>
			</form>

			<h2><?php esc_html_e( 'Latest acceptances', 'lpsp' ); ?></h2>
			<?php $rows = $this->recent_acceptances(); ?>
			<?php if ( ! $rows ) : ?>
				<p><?php esc_html_e( 'None yet. Bookings made while the checkbox is enabled will be listed here.', 'lpsp' ); ?></p>
			<?php else : ?>
				<table class="widefat striped" style="max-width:1000px">
					<thead><tr>
						<th><?php esc_html_e( 'Accepted (UTC)', 'lpsp' ); ?></th>
						<th><?php esc_html_e( 'Customer', 'lpsp' ); ?></th>
						<th><?php esc_html_e( 'Booking', 'lpsp' ); ?></th>
						<th><?php esc_html_e( 'Wording accepted', 'lpsp' ); ?></th>
					</tr></thead>
					<tbody>
					<?php foreach ( $rows as $row ) : ?>
						<?php $rec = json_decode( (string) $row->record, true ); ?>
						<tr>
							<td><?php echo esc_html( isset( $rec['at'] ) ? gmdate( 'Y-m-d H:i', strtotime( $rec['at'] ) ) : '' ); ?></td>
							<td><?php echo esc_html( trim( $row->first_name . ' ' . $row->last_name ) . ' ' . $row->email ); ?></td>
							<td><?php echo esc_html( '#' . (int) $row->booking_id . ' ' . $row->start_date ); ?></td>
							<td><?php echo esc_html( isset( $rec['text'] ) ? $rec['text'] : '' ); ?></td>
						</tr>
					<?php endforeach; ?>
					</tbody>
				</table>
			<?php endif; ?>
		</div>
		<?php
	}
}
