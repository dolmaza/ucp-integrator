# One backups bucket per merchant on Cloudflare R2. It outlives every down and up: it holds the
# nightly dumps while the merchant is live, and the final dump and Caddy's certificates while it is
# off. A bucket each, not a prefix each, so a merchant's Droplet can be given a token that reads no
# other merchant's dumps.
#
# The dumps hold vault-encrypted credentials and field-encrypted personal data. The vault master key
# is never stored here (ADR-0019): it stays on the operator's machine.

locals {
  # A merchant is a file in infra/merchants/. Adding the file and applying this stack makes its bucket.
  merchants = toset([
    for file in fileset("${path.module}/../../merchants", "*.tfvars") : trimsuffix(file, ".tfvars")
  ])

  # Near the Droplets in fra1 and ams3.
  r2_location = "weur"
}

resource "cloudflare_r2_bucket" "backups" {
  for_each = local.merchants

  account_id = var.cloudflare_account_id
  name       = "ucp-integrator-backups-${each.key}"
  location   = local.r2_location

  lifecycle {
    # The name becomes a bucket name, two DNS labels and a Droplet name.
    precondition {
      condition     = can(regex("^[a-z][a-z0-9-]{0,18}[a-z0-9]$", each.key))
      error_message = "infra/merchants/${each.key}.tfvars: a merchant name is 2 to 20 lowercase letters, digits and hyphens, starting with a letter."
    }
  }
}

# backup.sh writes nightly/ every night. final/ (the dump down.sh takes; it keeps the last three)
# and caddy/ (the parked certificates) are kept until a script deletes them.
resource "cloudflare_r2_bucket_lifecycle" "backups" {
  for_each = local.merchants

  account_id  = var.cloudflare_account_id
  bucket_name = cloudflare_r2_bucket.backups[each.key].name

  # Cloudflare returns rules sorted by id: keep them in that order, or every plan shows a reorder.
  rules = [{
    id         = "nightly"
    enabled    = true
    conditions = { prefix = "nightly/" }
    delete_objects_transition = {
      condition = { type = "Age", max_age = 14 * 86400 }
    }
  }]
}
