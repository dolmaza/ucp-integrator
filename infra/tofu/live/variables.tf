variable "state_passphrase" {
  description = "Encrypts the state and plans (TOFU_STATE_PASSPHRASE in tofu.env)."
  type        = string
  sensitive   = true
}

variable "merchant" {
  description = "The merchant's name: the name of its file in infra/merchants/. lib.sh sets it."
  type        = string

  validation {
    condition     = can(regex("^[a-z][a-z0-9-]{0,18}[a-z0-9]$", var.merchant))
    error_message = "A merchant name is 2 to 20 lowercase letters, digits and hyphens, starting with a letter."
  }
}

variable "cloudflare_zone_id" {
  description = "The zone the merchants' hostnames live in (CLOUDFLARE_ZONE_ID in tofu.env)."
  type        = string

  validation {
    condition     = var.cloudflare_zone_id != ""
    error_message = "CLOUDFLARE_ZONE_ID is empty in tofu.env: the live stack needs the domain's zone."
  }
}

variable "admin_ip" {
  description = "The operator's public IPv4 address, the only one let through to SSH. lib.sh looks it up on every run."
  type        = string

  validation {
    condition     = can(cidrhost("${var.admin_ip}/32", 0))
    error_message = "admin_ip must be an IPv4 address."
  }
}

variable "admin_public_key" {
  description = "The operator's SSH public key, for cloud-init (user ucp)."
  type        = string
}

variable "admin_key_fingerprint" {
  description = "The operator key's MD5 fingerprint, how the Droplet is given it whatever its name in the account."
  type        = string
}

variable "deploy_public_key" {
  description = "The deploy key's public half, for cloud-init (user deploy)."
  type        = string
}

# --- From infra/merchants/<name>.tfvars -----------------------------------------------------------

variable "region" {
  description = "The DigitalOcean region of everything this merchant runs. A change takes effect at the next up."
  type        = string
  default     = "fra1"
}

variable "size" {
  description = "The Droplet size. The runbook's minimum is 2 vCPU and 4 GB."
  type        = string
  default     = "s-2vcpu-4gb"
}

variable "mock_shop" {
  description = "Also point shop.<merchant>.<zone> at the Droplet, for the mock shop's payment page. Demo merchants only."
  type        = bool
  default     = false
}
