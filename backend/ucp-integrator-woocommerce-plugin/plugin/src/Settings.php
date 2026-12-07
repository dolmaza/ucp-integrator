<?php
/**
 * Plugin settings.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

/**
 * The shared secret and the integrator's webhook URL. Both may be pinned in wp-config.php
 * (UCP_INTEGRATOR_SECRET, UCP_INTEGRATOR_WEBHOOK_URL), which also hides them from the settings screen.
 */
final class Settings {

	public const OPTION_SECRET      = 'ucp_integrator_secret';
	public const OPTION_WEBHOOK_URL = 'ucp_integrator_webhook_url';

	/** Signs order webhooks only, so the integrator's request secret is never used in the other direction. */
	public const OPTION_WEBHOOK_SECRET = 'ucp_integrator_webhook_secret';
	private const PAGE              = 'ucp-integrator-connector';

	/**
	 * The HMAC secret shared with the integrator, or '' when not set up.
	 */
	public static function secret(): string {
		if ( defined( 'UCP_INTEGRATOR_SECRET' ) ) {
			return (string) constant( 'UCP_INTEGRATOR_SECRET' );
		}

		return (string) get_option( self::OPTION_SECRET, '' );
	}

	/**
	 * The secret order webhooks are signed with. A shop set up before webhooks had their own secret has none yet and
	 * goes on using the shared one until its admin sets one here and in the integrator.
	 */
	public static function webhook_secret(): string {
		$own = defined( 'UCP_INTEGRATOR_WEBHOOK_SECRET' )
			? (string) constant( 'UCP_INTEGRATOR_WEBHOOK_SECRET' )
			: (string) get_option( self::OPTION_WEBHOOK_SECRET, '' );

		return '' !== $own ? $own : self::secret();
	}

	/**
	 * Whether webhooks are signed with their own secret.
	 */
	public static function has_webhook_secret(): bool {
		return defined( 'UCP_INTEGRATOR_WEBHOOK_SECRET' )
			? '' !== (string) constant( 'UCP_INTEGRATOR_WEBHOOK_SECRET' )
			: '' !== (string) get_option( self::OPTION_WEBHOOK_SECRET, '' );
	}

	/**
	 * Where order webhooks go, or '' when they are off.
	 */
	public static function webhook_url(): string {
		if ( defined( 'UCP_INTEGRATOR_WEBHOOK_URL' ) ) {
			return (string) constant( 'UCP_INTEGRATOR_WEBHOOK_URL' );
		}

		return (string) get_option( self::OPTION_WEBHOOK_URL, '' );
	}

	/**
	 * Creates the secrets on first activation, so the shop is never open with an empty one. A shop that already has
	 * its shared secret keeps signing webhooks with it: giving it a webhook secret here would break its webhooks until
	 * the integrator was told the new one.
	 */
	public static function activate(): void {
		if ( '' === (string) get_option( self::OPTION_SECRET, '' ) ) {
			add_option( self::OPTION_SECRET, bin2hex( random_bytes( 32 ) ), '', false );
			if ( '' === (string) get_option( self::OPTION_WEBHOOK_SECRET, '' ) ) {
				add_option( self::OPTION_WEBHOOK_SECRET, bin2hex( random_bytes( 32 ) ), '', false );
			}
		}
	}

	/**
	 * Hooks the settings screen under WooCommerce.
	 */
	public static function register(): void {
		add_action( 'admin_menu', array( self::class, 'menu' ) );
		add_action( 'admin_init', array( self::class, 'fields' ) );
	}

	/**
	 * Adds the screen.
	 */
	public static function menu(): void {
		add_submenu_page(
			'woocommerce',
			__( 'UCP Integrator', 'ucp-integrator-connector' ),
			__( 'UCP Integrator', 'ucp-integrator-connector' ),
			'manage_woocommerce',
			self::PAGE,
			array( self::class, 'render' )
		);
	}

	/**
	 * Registers the options with sanitizers.
	 */
	public static function fields(): void {
		register_setting(
			self::PAGE,
			self::OPTION_SECRET,
			array(
				'type'              => 'string',
				'sanitize_callback' => static fn( $value ) => self::sanitize_secret( (string) $value, self::OPTION_SECRET ),
			)
		);
		register_setting(
			self::PAGE,
			self::OPTION_WEBHOOK_SECRET,
			array(
				'type'              => 'string',
				'sanitize_callback' => static fn( $value ) => self::sanitize_secret( (string) $value, self::OPTION_WEBHOOK_SECRET ),
			)
		);
		register_setting(
			self::PAGE,
			AddressLocale::OPTION,
			array(
				'type'              => 'string',
				'sanitize_callback' => static fn( $value ) => 'yes' === $value ? 'yes' : 'no',
			)
		);
		register_setting(
			self::PAGE,
			self::OPTION_WEBHOOK_URL,
			array(
				'type'              => 'string',
				'sanitize_callback' => static fn( $value ) => self::sanitize_webhook_url( (string) $value ),
			)
		);
	}

	/**
	 * Keeps the current secret when the field is left empty; refuses short ones.
	 */
	private static function sanitize_secret( string $value, string $option ): string {
		$value = trim( $value );
		if ( '' === $value ) {
			return (string) get_option( $option, '' );
		}

		if ( strlen( $value ) < 32 ) {
			add_settings_error( $option, 'short', __( 'The secret must be at least 32 characters.', 'ucp-integrator-connector' ) );
			return (string) get_option( $option, '' );
		}

		if ( self::OPTION_WEBHOOK_SECRET === $option && hash_equals( self::secret(), $value ) ) {
			add_settings_error( $option, 'same', __( 'The webhook secret must differ from the shared secret.', 'ucp-integrator-connector' ) );
			return (string) get_option( $option, '' );
		}

		return $value;
	}

	/**
	 * Accepts https URLs only (http for local development on localhost).
	 */
	private static function sanitize_webhook_url( string $value ): string {
		$value = esc_url_raw( trim( $value ), array( 'https', 'http' ) );
		if ( '' === $value ) {
			return '';
		}

		$scheme = wp_parse_url( $value, PHP_URL_SCHEME );
		$host   = (string) wp_parse_url( $value, PHP_URL_HOST );
		if ( 'https' !== $scheme && ! in_array( wp_get_environment_type(), array( 'local', 'development' ), true ) ) {
			add_settings_error( self::OPTION_WEBHOOK_URL, 'insecure', __( 'The webhook URL must use https.', 'ucp-integrator-connector' ) );
			return (string) get_option( self::OPTION_WEBHOOK_URL, '' );
		}

		return '' === $host ? '' : $value;
	}

	/**
	 * The settings screen.
	 */
	public static function render(): void {
		if ( ! current_user_can( 'manage_woocommerce' ) ) {
			return;
		}

		$pinned_secret  = defined( 'UCP_INTEGRATOR_SECRET' );
		$pinned_webhook = defined( 'UCP_INTEGRATOR_WEBHOOK_URL' );
		$pinned_signing = defined( 'UCP_INTEGRATOR_WEBHOOK_SECRET' );
		$api_base       = rest_url( RestApi::NAMESPACE );
		?>
		<div class="wrap">
			<h1><?php esc_html_e( 'UCP Integrator', 'ucp-integrator-connector' ); ?></h1>
			<p><?php esc_html_e( 'The integrator signs every request to this shop with the shared secret; store it in the integrator\'s vault for the connector\'s HMAC authentication. This shop signs the order webhooks it sends back with the webhook secret; store that one in the integrator\'s vault as the platform webhook secret.', 'ucp-integrator-connector' ); ?></p>
			<p><?php esc_html_e( 'Connector API:', 'ucp-integrator-connector' ); ?> <code><?php echo esc_html( $api_base ); ?></code></p>
			<form method="post" action="options.php">
				<?php settings_fields( self::PAGE ); ?>
				<table class="form-table" role="presentation">
					<tr>
						<th scope="row"><label for="ucp-secret"><?php esc_html_e( 'Shared secret', 'ucp-integrator-connector' ); ?></label></th>
						<td>
							<?php if ( $pinned_secret ) : ?>
								<p><?php esc_html_e( 'Set in wp-config.php (UCP_INTEGRATOR_SECRET).', 'ucp-integrator-connector' ); ?></p>
							<?php else : ?>
								<input id="ucp-secret" name="<?php echo esc_attr( self::OPTION_SECRET ); ?>" type="password" class="regular-text" autocomplete="new-password" placeholder="<?php esc_attr_e( 'Leave empty to keep the current secret', 'ucp-integrator-connector' ); ?>" />
								<p class="description">
									<?php esc_html_e( 'Current secret:', 'ucp-integrator-connector' ); ?>
									<code><?php echo esc_html( self::secret() ); ?></code>
								</p>
							<?php endif; ?>
						</td>
					</tr>
					<tr>
						<th scope="row"><label for="ucp-webhook-secret"><?php esc_html_e( 'Webhook secret', 'ucp-integrator-connector' ); ?></label></th>
						<td>
							<?php if ( $pinned_signing ) : ?>
								<p><?php esc_html_e( 'Set in wp-config.php (UCP_INTEGRATOR_WEBHOOK_SECRET).', 'ucp-integrator-connector' ); ?></p>
							<?php else : ?>
								<input id="ucp-webhook-secret" name="<?php echo esc_attr( self::OPTION_WEBHOOK_SECRET ); ?>" type="password" class="regular-text" autocomplete="new-password" placeholder="<?php esc_attr_e( 'Leave empty to keep the current secret', 'ucp-integrator-connector' ); ?>" />
								<?php if ( self::has_webhook_secret() ) : ?>
									<p class="description">
										<?php esc_html_e( 'Current secret:', 'ucp-integrator-connector' ); ?>
										<code><?php echo esc_html( self::webhook_secret() ); ?></code>
									</p>
								<?php else : ?>
									<p class="description"><?php esc_html_e( 'Not set: order webhooks are still signed with the shared secret. Enter a different secret of at least 32 characters here, then store the same value in the integrator as the platform webhook secret.', 'ucp-integrator-connector' ); ?></p>
								<?php endif; ?>
							<?php endif; ?>
						</td>
					</tr>
					<tr>
						<th scope="row"><label for="ucp-webhook"><?php esc_html_e( 'Order webhook URL', 'ucp-integrator-connector' ); ?></label></th>
						<td>
							<?php if ( $pinned_webhook ) : ?>
								<p><code><?php echo esc_html( self::webhook_url() ); ?></code> <?php esc_html_e( '(set in wp-config.php)', 'ucp-integrator-connector' ); ?></p>
							<?php else : ?>
								<input id="ucp-webhook" name="<?php echo esc_attr( self::OPTION_WEBHOOK_URL ); ?>" type="url" class="regular-text" value="<?php echo esc_attr( self::webhook_url() ); ?>" placeholder="https://gateway.example.com/platform/webhooks/orders" />
								<p class="description"><?php esc_html_e( 'Leave empty to rely on the integrator\'s polling alone.', 'ucp-integrator-connector' ); ?></p>
							<?php endif; ?>
						</td>
					</tr>
					<tr>
						<th scope="row"><?php esc_html_e( 'Georgian addresses', 'ucp-integrator-connector' ); ?></th>
						<td>
							<input type="hidden" name="<?php echo esc_attr( AddressLocale::OPTION ); ?>" value="no" />
							<label>
								<input type="checkbox" name="<?php echo esc_attr( AddressLocale::OPTION ); ?>" value="yes" <?php checked( AddressLocale::enabled() ); ?> />
								<?php esc_html_e( 'Make region and postcode optional for addresses in Georgia', 'ucp-integrator-connector' ); ?>
							</label>
							<p class="description"><?php esc_html_e( 'WooCommerce has no address rules for Georgia and otherwise requires both, which most Georgian addresses lack. Applies to every checkout in the shop.', 'ucp-integrator-connector' ); ?></p>
						</td>
					</tr>
				</table>
				<?php submit_button(); ?>
			</form>
		</div>
		<?php
	}
}
