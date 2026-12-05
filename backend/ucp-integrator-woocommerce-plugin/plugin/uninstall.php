<?php
/**
 * Removes the plugin's settings. Orders keep their UCP metadata, which is part of the shop's records.
 *
 * @package UcpIntegrator\Connector
 */

defined( 'WP_UNINSTALL_PLUGIN' ) || exit;

delete_option( 'ucp_integrator_secret' );
delete_option( 'ucp_integrator_webhook_url' );
