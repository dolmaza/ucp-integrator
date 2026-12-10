# One merchant's Droplet: Ubuntu 24.04, first booted by cloud-init.yaml (next to this file) with the
# two public keys filled in. No DigitalOcean backups: the nightly dumps go to R2, and the Droplet is
# rebuilt from code. No block volume and no reserved IP: both would be billed while the merchant is off.

locals {
  name = "ucp-${var.merchant}"
  tags = ["ucp-integrator", "ucp-merchant-${var.merchant}", "managed-by-tofu"]

  user_data = replace(
    replace(file("${path.module}/cloud-init.yaml"), "__ADMIN_PUBLIC_KEY__", trimspace(var.admin_public_key)),
    "__DEPLOY_PUBLIC_KEY__", trimspace(var.deploy_public_key)
  )
}

resource "digitalocean_droplet" "app" {
  name       = local.name
  region     = var.region
  size       = var.size
  image      = "ubuntu-24-04-x64"
  vpc_uuid   = digitalocean_vpc.main.id
  ssh_keys   = [var.admin_key_fingerprint]
  monitoring = true
  backups    = false
  user_data  = local.user_data
  tags       = local.tags

  lifecycle {
    # Both only matter at the first boot. A later edit of cloud-init.yaml, or a newer image slug,
    # must not rebuild a live Droplet: it takes effect at the next up.
    ignore_changes = [user_data, image]
  }
}

# The Droplet goes into the project the foundation stack keeps.
data "digitalocean_project" "main" {
  name = "ucp-integrator"
}

resource "digitalocean_project_resources" "main" {
  project   = data.digitalocean_project.main.id
  resources = [digitalocean_droplet.app.urn]
}
