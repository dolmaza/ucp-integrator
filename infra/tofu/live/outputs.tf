output "droplet_ip" {
  description = "The Droplet's public address."
  value       = digitalocean_droplet.app.ipv4_address
}

output "droplet_id" {
  value = digitalocean_droplet.app.id
}

output "size" {
  value = digitalocean_droplet.app.size
}

output "ucp_domain" {
  description = "UCP_DOMAIN in the server's .env."
  value       = local.hostnames.ucp
}

output "admin_domain" {
  description = "ADMIN_DOMAIN in the server's .env."
  value       = local.hostnames.admin
}

output "shop_domain" {
  description = "The mock shop's host, or \"\" for a merchant without one."
  value       = lookup(local.hostnames, "shop", "")
}
