# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Sends one signed delivery to the webhook of the workflow demo, which opens a support ticket.

.DESCRIPTION
	Signs the body as GitHub does: the header X-Hub-Signature-256 holds "sha256=" and the hex HMAC-SHA256 of the body bytes under
	the secret. The default secret is the development value of the demo's appsettings.json. Sending the same ticket again answers
	200 with the address of the run it already has.

.EXAMPLE
	pwsh ./samples/Web/WorkflowDemo/Send-DemoWebhook.ps1 -TicketId T-1001
#>
param(
	[string]$ApiUrl = 'http://localhost:5280',
	[string]$Secret = 'demo-webhook-secret-for-development-only',
	[string]$TicketId = 'T-1001',
	[string]$Subject = 'Where is my parcel?'
)

$ErrorActionPreference = 'Stop'

$body = [System.Text.Encoding]::UTF8.GetBytes((@{ id = $TicketId; subject = $Subject } | ConvertTo-Json -Compress))
$hmac = [System.Security.Cryptography.HMACSHA256]::new([System.Text.Encoding]::UTF8.GetBytes($Secret))
$signature = 'sha256=' + [System.BitConverter]::ToString($hmac.ComputeHash($body)).Replace('-', '').ToLowerInvariant()

$response = Invoke-WebRequest -Method Post -Uri "$($ApiUrl.TrimEnd('/'))/v1/api/support/webhooks/tickets" `
	-ContentType 'application/json' -Headers @{ 'X-Hub-Signature-256' = $signature } -Body $body

# 202: a ticket was opened; 200: this delivery already has one. The address is where the run can be read.
"$($response.StatusCode) $($response.Headers.Location)"
