#!/bin/sh
# Builds build/ucp-integrator-connector-<version>.zip: the plugin/ folder as WordPress installs it
# (top-level folder "ucp-integrator-connector"), without tests or development files.
set -eu
cd "$(dirname "$0")/.."
VERSION=$(sed -n "s/^ \* Version: *\(.*\)$/\1/p" plugin/ucp-integrator-connector.php | tr -d '\r')
[ -n "$VERSION" ] || { echo "No version in the plugin header" >&2; exit 1; }
rm -rf build && mkdir -p build/stage
cp -R plugin build/stage/ucp-integrator-connector
( cd build/stage && zip -qr "../ucp-integrator-connector-$VERSION.zip" ucp-integrator-connector )
rm -rf build/stage
echo "build/ucp-integrator-connector-$VERSION.zip"
