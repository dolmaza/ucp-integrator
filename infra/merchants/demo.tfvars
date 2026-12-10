# The demo merchant: the gateway with the mock shop beside it, raised for a demo and dropped after.
# The file's name is the merchant's name. The foundation stack makes a backups bucket for every file
# here; the live stack (phase 3) reads the values.

region = "fra1"
size   = "s-2vcpu-4gb"

# Runs the mock shop on the same Droplet (phase 4). Never for a real merchant.
mock_shop = true
