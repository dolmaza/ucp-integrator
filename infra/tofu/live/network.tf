# The merchant's network: its own VPC, a firewall, and its hostnames.
#
# Caddy on the Droplet terminates TLS itself (ADR-0019), so 80 and 443 are open to everyone: agents
# and Let's Encrypt reach it directly. SSH is open to the operator's address only.

resource "digitalocean_vpc" "main" {
  name   = "${local.name}-${var.region}"
  region = var.region
}

resource "digitalocean_firewall" "main" {
  # lib.sh (open_ssh) finds it by this name.
  name        = local.name
  droplet_ids = [digitalocean_droplet.app.id]

  inbound_rule {
    protocol         = "tcp"
    port_range       = "80"
    source_addresses = ["0.0.0.0/0", "::/0"]
  }

  inbound_rule {
    protocol         = "tcp"
    port_range       = "443"
    source_addresses = ["0.0.0.0/0", "::/0"]
  }

  # HTTP/3.
  inbound_rule {
    protocol         = "udp"
    port_range       = "443"
    source_addresses = ["0.0.0.0/0", "::/0"]
  }

  inbound_rule {
    protocol         = "tcp"
    port_range       = "22"
    source_addresses = ["${var.admin_ip}/32"]
  }

  outbound_rule {
    protocol              = "tcp"
    port_range            = "all"
    destination_addresses = ["0.0.0.0/0", "::/0"]
  }

  outbound_rule {
    protocol              = "udp"
    port_range            = "all"
    destination_addresses = ["0.0.0.0/0", "::/0"]
  }

  outbound_rule {
    protocol              = "icmp"
    destination_addresses = ["0.0.0.0/0", "::/0"]
  }
}

# --- Hostnames ------------------------------------------------------------------------------------
# agents.<merchant>.<zone> and admin.<merchant>.<zone>, DNS only (not proxied): a proxy in front of
# Caddy would change what the api sees as the client and what agents sign (ADR-0019). Every up gives
# a new address, hence the short TTL. The records go with the Droplet on a down.

data "cloudflare_zone" "main" {
  zone_id = var.cloudflare_zone_id
}

locals {
  zone = data.cloudflare_zone.main.name

  hostnames = merge(
    {
      ucp   = "agents.${var.merchant}.${local.zone}"
      admin = "admin.${var.merchant}.${local.zone}"
    },
    var.mock_shop ? { shop = "shop.${var.merchant}.${local.zone}" } : {}
  )
}

resource "cloudflare_dns_record" "host" {
  for_each = local.hostnames

  zone_id = var.cloudflare_zone_id
  name    = each.value
  type    = "A"
  content = digitalocean_droplet.app.ipv4_address
  ttl     = 60
  proxied = false
  comment = "ucp-integrator merchant ${var.merchant}; managed by OpenTofu"
}
