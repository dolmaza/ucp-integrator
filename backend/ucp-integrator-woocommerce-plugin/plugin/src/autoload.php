<?php
/**
 * PSR-4 style loader for the plugin's classes, so the zip needs no Composer vendor directory.
 *
 * @package UcpIntegrator\Connector
 */

spl_autoload_register(
	static function ( string $class_name ): void {
		$prefix = 'UcpIntegrator\\Connector\\';
		if ( ! str_starts_with( $class_name, $prefix ) ) {
			return;
		}

		$file = __DIR__ . '/' . str_replace( '\\', '/', substr( $class_name, strlen( $prefix ) ) ) . '.php';
		if ( is_file( $file ) ) {
			require_once $file;
		}
	}
);
