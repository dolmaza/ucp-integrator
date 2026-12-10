# The foundation stack: what stays while every merchant is off (docs/plans/on-demand-infrastructure.md).
# down.sh never destroys it. Run it through tools/infra/tofu.sh, which loads
# ~/.ucp-integrator/tofu.env (tools/infra/tofu.env.example) and points the backend at R2.

terraform {
  required_version = "~> 1.10.0"

  required_providers {
    cloudflare = {
      source = "cloudflare/cloudflare"
      # v5 renamed resources (cloudflare_dns_record, …). Read the upgrade guide before moving past 5.30.
      version = "~> 5.30.0"
    }
    digitalocean = {
      source  = "digitalocean/digitalocean"
      version = "~> 2.111.0"
    }
  }

  # State lives in the R2 bucket ucp-integrator-tfstate, made by hand (infra/README.md). tofu.sh sets
  # its endpoint (AWS_ENDPOINT_URL_S3) and keys. R2 implements neither the account lookup nor the
  # checksums the S3 backend asks for by default, hence the skip_* flags.
  backend "s3" {
    bucket                      = "ucp-integrator-tfstate"
    key                         = "foundation/terraform.tfstate"
    region                      = "auto"
    use_path_style              = true
    use_lockfile                = true
    skip_credentials_validation = true
    skip_region_validation      = true
    skip_requesting_account_id  = true
    skip_metadata_api_check     = true
    skip_s3_checksum            = true
  }

  # The state holds the account's identifiers, so it is encrypted before it leaves this machine.
  # The passphrase is in the password manager; without it the state can't be read.
  encryption {
    key_provider "pbkdf2" "state" {
      passphrase = var.state_passphrase
    }

    method "aes_gcm" "state" {
      keys = key_provider.pbkdf2.state
    }

    state {
      method   = method.aes_gcm.state
      enforced = true
    }

    plan {
      method   = method.aes_gcm.state
      enforced = true
    }
  }
}

provider "cloudflare" {
  # From CLOUDFLARE_API_TOKEN.
}

provider "digitalocean" {
  # From DIGITALOCEAN_TOKEN.
}
