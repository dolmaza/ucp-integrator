# Executed by Azure Run Command with /bin/sh. The workflow prepends the tested commit SHA.
set -eu
case "$release_sha" in ''|*[!0-9a-f]*) exit 2 ;; esac
[ "${#release_sha}" -eq 40 ]

base=/home/azureuser/ucp-gateway
test -s "$base/.env"
install -d /opt/ucp-gateway/releases
release="/opt/ucp-gateway/releases/$release_sha"
if [ ! -d "$release" ]; then
    stage=$(mktemp -d /opt/ucp-gateway/releases/.stage-XXXXXXXX)
    trap 'rm -rf "$stage"' EXIT
    curl -fsSL --retry 3 --max-time 90 \
        "https://codeload.github.com/TragicCow/AIHakathon/tar.gz/$release_sha" -o "$stage/source.tgz"
    mkdir "$stage/source"
    tar xzf "$stage/source.tgz" --no-same-owner --strip-components=1 -C "$stage/source"
    mv "$stage/source" "$release"
fi

cd "$release"
docker compose --project-name ucp-gateway --env-file "$base/.env" up -d --build --remove-orphans 2>&1
echo "DEPLOYED $release_sha"
