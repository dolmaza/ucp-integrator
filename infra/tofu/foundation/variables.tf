variable "state_passphrase" {
  description = "Encrypts the state and plans (TOFU_STATE_PASSPHRASE in tofu.env)."
  type        = string
  sensitive   = true
}

variable "cloudflare_account_id" {
  description = "The Cloudflare account that owns R2."
  type        = string
}

variable "deploy_public_key" {
  description = "The deploy key's public half (~/.ssh/ucp-integrator-deploy.pub): user deploy on every Droplet, for releases."
  type        = string
}
