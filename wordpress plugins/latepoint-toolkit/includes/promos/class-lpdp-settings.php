<?php
/**
 * Admin page (LatePoint Toolkit > Promo links): create discount promos and get
 * the link plus a printable QR code for each.
 */

if ( ! defined( 'ABSPATH' ) ) {
	exit;
}

class LPDP_Settings {

	const SLUG = 'lpdp-settings';

	public function __construct() {
		add_action( 'admin_menu', array( $this, 'register_menu' ) );
		add_action( 'admin_init', array( $this, 'handle_actions' ) );
	}

	public static function page_url( $args = array() ) {
		return add_query_arg( array_merge( array( 'page' => self::SLUG ), $args ), admin_url( 'admin.php' ) );
	}

	public function register_menu() {
		add_submenu_page(
			LPICS_SETTINGS_SLUG,
			__( 'LatePoint Promo links', 'lpsp' ),
			__( 'Promo links', 'lpsp' ),
			'manage_options',
			self::SLUG,
			array( $this, 'render' )
		);
	}

	private function post( $key ) {
		return isset( $_POST[ $key ] ) ? sanitize_text_field( wp_unslash( $_POST[ $key ] ) ) : '';
	}

	public function handle_actions() {
		if ( empty( $_POST['lpdp_action'] ) || ! current_user_can( 'manage_options' ) ) {
			return;
		}
		check_admin_referer( 'lpdp_admin' );
		$action = sanitize_key( wp_unslash( $_POST['lpdp_action'] ) );
		$id     = isset( $_POST['promo_id'] ) ? (int) $_POST['promo_id'] : 0;

		if ( 'save_url' === $action ) {
			update_option( 'lpdp_booking_url', esc_url_raw( $this->post( 'booking_url' ) ) );
			$this->done( 'saved' );
		} elseif ( 'create_promo' === $action ) {
			$result = LPDP_Promos::create(
				$this->post( 'promo_code' ),
				$this->post( 'promo_type' ),
				str_replace( ',', '.', $this->post( 'promo_value' ) ),
				(int) $this->post( 'promo_service' ),
				$this->post( 'promo_starts' ),
				$this->post( 'promo_expires' ),
				(int) $this->post( 'promo_max_uses' ),
				$this->post( 'promo_note' )
			);
			if ( is_wp_error( $result ) ) {
				wp_safe_redirect( self::page_url( array( 'lpdp_msg' => 'error', 'lpdp_err' => rawurlencode( $result->get_error_message() ) ) ) );
				exit;
			}
			$this->done( 'created' );
		} elseif ( 'toggle_promo' === $action ) {
			$promo = LPDP_Promos::find( $id );
			if ( $promo ) {
				LPDP_Promos::set_active( $id, ! (int) $promo->active );
			}
			$this->done( 'updated' );
		} elseif ( 'delete_promo' === $action ) {
			LPDP_Promos::delete( $id );
			$this->done( 'deleted' );
		}
	}

	private function done( $msg ) {
		wp_safe_redirect( self::page_url( array( 'lpdp_msg' => $msg ) ) );
		exit;
	}

	private static function status_label( $promo ) {
		$labels = array(
			''         => __( 'Active', 'lpsp' ),
			'inactive' => __( 'Paused', 'lpsp' ),
			'not_started' => __( 'Not started yet', 'lpsp' ),
			'expired'  => __( 'Expired', 'lpsp' ),
			'used_up'  => __( 'Used up', 'lpsp' ),
		);
		$p = LPDP_Promos::problem( $promo );
		return isset( $labels[ $p ] ) ? $labels[ $p ] : $p;
	}

	public function render() {
		if ( ! current_user_can( 'manage_options' ) ) {
			return;
		}
		$msg = isset( $_GET['lpdp_msg'] ) ? sanitize_key( wp_unslash( $_GET['lpdp_msg'] ) ) : '';
		?>
		<div class="wrap">
			<h1><?php esc_html_e( 'LatePoint Promo links', 'lpsp' ); ?></h1>
			<?php
			$notices = array(
				'saved'   => __( 'Booking page saved.', 'lpsp' ),
				'created' => __( 'Promo created.', 'lpsp' ),
				'updated' => __( 'Promo updated.', 'lpsp' ),
				'deleted' => __( 'Promo deleted.', 'lpsp' ),
			);
			if ( isset( $notices[ $msg ] ) ) {
				printf( '<div class="notice notice-success is-dismissible"><p>%s</p></div>', esc_html( $notices[ $msg ] ) );
			} elseif ( 'error' === $msg ) {
				$err = isset( $_GET['lpdp_err'] ) ? sanitize_text_field( rawurldecode( wp_unslash( $_GET['lpdp_err'] ) ) ) : '';
				printf( '<div class="notice notice-error"><p>%s</p></div>', esc_html( $err ) );
			}
			?>
			<p class="description" style="max-width:800px">
				<?php esc_html_e( 'A promo link carries a discount code in its address. Whoever opens the link (for example by scanning the QR code) sees the lower price on the booking form and is charged it. The discount only works between the start and end you set (site time zone) and is remembered for 24 hours in a browser cookie. If a page cache serves your booking page, exclude the lp_promo parameter from caching.', 'lpsp' ); ?>
			</p>

			<h2><?php esc_html_e( 'Booking page', 'lpsp' ); ?></h2>
			<form method="post">
				<?php wp_nonce_field( 'lpdp_admin' ); ?>
				<input type="hidden" name="lpdp_action" value="save_url">
				<input type="url" name="booking_url" value="<?php echo esc_attr( get_option( 'lpdp_booking_url', '' ) ); ?>" class="regular-text" placeholder="<?php echo esc_attr( home_url( '/' ) ); ?>">
				<?php submit_button( __( 'Save', 'lpsp' ), 'secondary', 'submit', false ); ?>
				<p class="description"><?php esc_html_e( 'The address that opens your booking form, for example https://anagsevilla.ch/?latepoint=instant (leave selected_service out). A promo tied to one service adds that service to its link by itself; a promo for all services lets the customer pick. Empty = the home page.', 'lpsp' ); ?></p>
			</form>

			<h2><?php esc_html_e( 'New promo', 'lpsp' ); ?></h2>
			<form method="post" style="margin:12px 0">
				<?php wp_nonce_field( 'lpdp_admin' ); ?>
				<input type="hidden" name="lpdp_action" value="create_promo">
				<input type="text" name="promo_code" placeholder="<?php esc_attr_e( 'Code, e.g. FLYER10', 'lpsp' ); ?>" required>
				<select name="promo_type">
					<option value="percent"><?php esc_html_e( '% off', 'lpsp' ); ?></option>
					<option value="fixed"><?php esc_html_e( 'Amount off', 'lpsp' ); ?></option>
				</select>
				<input type="text" name="promo_value" placeholder="<?php esc_attr_e( 'Value', 'lpsp' ); ?>" class="small-text" required>
				<select name="promo_service">
					<option value="0"><?php esc_html_e( 'All services', 'lpsp' ); ?></option>
					<?php foreach ( LPICS_Options::services_in_order() as $sid => $sname ) : ?>
						<option value="<?php echo (int) $sid; ?>"><?php echo esc_html( $sname ); ?></option>
					<?php endforeach; ?>
				</select>
				<label><?php esc_html_e( 'Starts', 'lpsp' ); ?> <input type="datetime-local" name="promo_starts"></label>
				<label><?php esc_html_e( 'Ends', 'lpsp' ); ?> <input type="datetime-local" name="promo_expires"></label>
				<input type="number" min="0" name="promo_max_uses" placeholder="<?php esc_attr_e( 'Max uses (0 = no limit)', 'lpsp' ); ?>" class="small-text" style="width:150px">
				<input type="text" name="promo_note" placeholder="<?php esc_attr_e( 'Note (for example "flyer May")', 'lpsp' ); ?>">
				<?php submit_button( __( 'Create promo', 'lpsp' ), 'secondary', 'submit', false ); ?>
			</form>

			<h2><?php esc_html_e( 'Promos', 'lpsp' ); ?></h2>
			<table class="widefat striped" style="max-width:1100px">
				<thead><tr>
					<th><?php esc_html_e( 'Code', 'lpsp' ); ?></th>
					<th><?php esc_html_e( 'Discount', 'lpsp' ); ?></th>
					<th><?php esc_html_e( 'Service', 'lpsp' ); ?></th>
					<th><?php esc_html_e( 'Starts', 'lpsp' ); ?></th>
					<th><?php esc_html_e( 'Ends', 'lpsp' ); ?></th>
					<th><?php esc_html_e( 'Uses', 'lpsp' ); ?></th>
					<th><?php esc_html_e( 'Status', 'lpsp' ); ?></th>
					<th><?php esc_html_e( 'Link and QR code', 'lpsp' ); ?></th>
					<th></th>
				</tr></thead>
				<tbody>
				<?php
				$promos   = LPDP_Promos::all();
				$services = LPICS_Options::services_in_order();
				if ( ! $promos ) {
					echo '<tr><td colspan="9">' . esc_html__( 'No promos yet.', 'lpsp' ) . '</td></tr>';
				}
				foreach ( $promos as $p ) :
					$link = LPDP_Promos::link_for( $p );
					$svg  = LPSP_QRBill::svg( $link, 140, false );
					$disc = 'fixed' === $p->type ? number_format( (float) $p->value, 2, '.', "'" ) : rtrim( rtrim( number_format( (float) $p->value, 2, '.', '' ), '0' ), '.' ) . '%';
					?>
					<tr>
						<td><code><?php echo esc_html( $p->code ); ?></code><?php echo $p->note ? '<br><small>' . esc_html( $p->note ) . '</small>' : ''; ?></td>
						<td><?php echo esc_html( $disc ); ?></td>
						<td><?php echo esc_html( (int) $p->service_id && isset( $services[ (int) $p->service_id ] ) ? $services[ (int) $p->service_id ] : __( 'All', 'lpsp' ) ); ?></td>
						<td><?php echo esc_html( $p->starts_at ? substr( $p->starts_at, 0, 16 ) : '-' ); ?></td>
						<td><?php echo esc_html( $p->expires_at ? substr( $p->expires_at, 0, 16 ) : '-' ); ?></td>
						<td><?php echo esc_html( (int) $p->uses . ( (int) $p->max_uses ? ' / ' . (int) $p->max_uses : '' ) ); ?></td>
						<td><?php echo esc_html( self::status_label( $p ) ); ?></td>
						<td>
							<input type="text" readonly value="<?php echo esc_attr( $link ); ?>" class="large-text" onclick="this.select()" style="margin-bottom:6px">
							<div><?php echo $svg; // phpcs:ignore WordPress.Security.EscapeOutput -- generated SVG, no user markup. ?></div>
							<a download="promo-<?php echo esc_attr( strtolower( $p->code ) ); ?>.svg" href="data:image/svg+xml;base64,<?php echo esc_attr( base64_encode( LPSP_QRBill::svg( $link, 600, false ) ) ); ?>"><?php esc_html_e( 'Download QR (SVG)', 'lpsp' ); ?></a>
						</td>
						<td>
							<form method="post" style="display:inline">
								<?php wp_nonce_field( 'lpdp_admin' ); ?>
								<input type="hidden" name="lpdp_action" value="toggle_promo">
								<input type="hidden" name="promo_id" value="<?php echo (int) $p->id; ?>">
								<button class="button-link" type="submit"><?php echo (int) $p->active ? esc_html__( 'Pause', 'lpsp' ) : esc_html__( 'Resume', 'lpsp' ); ?></button>
							</form>
							|
							<form method="post" style="display:inline" onsubmit="return confirm('<?php echo esc_js( __( 'Delete this promo? Printed QR codes stop working.', 'lpsp' ) ); ?>')">
								<?php wp_nonce_field( 'lpdp_admin' ); ?>
								<input type="hidden" name="lpdp_action" value="delete_promo">
								<input type="hidden" name="promo_id" value="<?php echo (int) $p->id; ?>">
								<button class="button-link-delete" type="submit"><?php esc_html_e( 'Delete', 'lpsp' ); ?></button>
							</form>
						</td>
					</tr>
				<?php endforeach; ?>
				</tbody>
			</table>
		</div>
		<?php
	}
}
