# What stays on DigitalOcean while every merchant is off: the project and the deploy key, which cost
# nothing. Each merchant's live stack assigns its Droplet to the project.
#
# The operator's own SSH key is not managed here: an account holds a public key once, and other
# projects in the same account may already own it. The live stack gives it to the Droplet by its
# fingerprint (TF_VAR_admin_key_fingerprint).

resource "digitalocean_project" "main" {
  name        = "ucp-integrator"
  description = "UCP Integrator: one Droplet per merchant, on demand"
  purpose     = "Web Application"
  environment = "Production"
  # Its resources are assigned by the live stacks (digitalocean_project_resources), not listed here.
}

resource "digitalocean_ssh_key" "deploy" {
  name       = "ucp-integrator-deploy"
  public_key = trimspace(var.deploy_public_key)
}
