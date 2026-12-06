#!/usr/bin/env bash
# Creates the Azure VM that hosts the Compose stack: Ubuntu 24.04 with Docker, a static public IP with a DNS name,
# ports 80/443 open, SSH only from the address that runs this script. Run once from a machine logged in with `az login`.
set -euo pipefail

RG=${RG:-ucp-gateway-rg}
LOCATION=${LOCATION:-swedencentral}  # the student subscription allows few regions; this one offers the size
VM=${VM:-ucp-gateway}
SIZE=${SIZE:-Standard_B2ats_v2}
DNS_LABEL=${DNS_LABEL:-ucp-gateway-ge}
SSH_KEY=${SSH_KEY:-$HOME/.ssh/ucp_gateway_ed25519}

[ -f "$SSH_KEY" ] || ssh-keygen -t ed25519 -N "" -C "ucp-gateway deploy" -f "$SSH_KEY"
MY_IP=$(curl -fsS https://api.ipify.org)

az group create -n "$RG" -l "$LOCATION" -o none
az vm create -g "$RG" -n "$VM" -l "$LOCATION" --size "$SIZE" --image Ubuntu2404 \
  --admin-username azureuser --ssh-key-values "$SSH_KEY.pub" \
  --public-ip-sku Standard --public-ip-address-allocation static --public-ip-address-dns-name "$DNS_LABEL" \
  --nsg-rule NONE --os-disk-size-gb 30 --custom-data "$(dirname "$0")/cloud-init.yaml" -o none
NSG=$(az network nsg list -g "$RG" --query "[0].name" -o tsv)
az network nsg rule create -g "$RG" --nsg-name "$NSG" -n ssh-from-deployer --priority 1000 \
  --source-address-prefixes "$MY_IP/32" --destination-port-ranges 22 --protocol Tcp --access Allow -o none
az network nsg rule create -g "$RG" --nsg-name "$NSG" -n web --priority 1010 \
  --destination-port-ranges 80 443 --protocol Tcp --access Allow -o none

echo "https://$(az network public-ip list -g "$RG" --query "[0].dnsSettings.fqdn" -o tsv)"
