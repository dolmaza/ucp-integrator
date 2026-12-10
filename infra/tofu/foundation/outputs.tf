output "project_id" {
  description = "The DigitalOcean project every merchant's Droplet is assigned to."
  value       = digitalocean_project.main.id
}

output "deploy_key_fingerprint" {
  description = "The deploy key as DigitalOcean knows it, for the Droplets."
  value       = digitalocean_ssh_key.deploy.fingerprint
}

output "r2_endpoint" {
  description = "The S3 endpoint of the account's R2, for rclone."
  value       = "https://${var.cloudflare_account_id}.r2.cloudflarestorage.com"
}

output "backup_buckets" {
  description = "Merchant name to its backups bucket."
  value       = { for name, bucket in cloudflare_r2_bucket.backups : name => bucket.name }
}
