# The configuration of the demo's infrastructure change. It uses the built-in terraform_data resource only, so that
# init downloads nothing.

variable "name" {
  type    = string
  default = "demo"
}

resource "terraform_data" "release" {
  input = var.name
}

output "name" {
  value = terraform_data.release.output
}
