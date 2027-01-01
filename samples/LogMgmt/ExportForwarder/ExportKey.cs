// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Text.Encodings.Web;

using GoldBull.LogMgmt.Api;
using GoldBull.LogMgmt.Security;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace GoldBull.LogMgmt.ExportForwarder;

/// <summary>
/// Signs in the one caller of this process by a key made at start. It may read and export, but not read sensitive data.
/// </summary>
internal sealed class ExportKeyHandler(IOptionsMonitor<ExportKeyOptions> options, ILoggerFactory logger, UrlEncoder encoder)
	: AuthenticationHandler<ExportKeyOptions>(options, logger, encoder)
{
	public const string SCHEME = "ExportKey";
	public const string HEADER = "x-export-key";

	protected override Task<AuthenticateResult> HandleAuthenticateAsync()
	{
		if (Request.Headers[HEADER] != Options.Key)
		{
			return Task.FromResult(AuthenticateResult.Fail("The key is not known."));
		}

		ClaimsPrincipal caller = new(new ClaimsIdentity(
			[new Claim("sub", "forwarder"), new Claim("scope", $"{LogMgmtApiPolicyNames.READ} {LogMgmtApiPolicyNames.EXPORT}")], Scheme.Name));

		return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(caller, Scheme.Name)));
	}
}

internal sealed class ExportKeyOptions : AuthenticationSchemeOptions
{
	public string Key { get; set; } = string.Empty;
}

/// <summary>Lets the signed-in caller export every application. A real host asks its own records.</summary>
internal sealed class ExportAuthorizer : ILogQueryAuthorizer
{
	public Task<LogQueryAccess> GetAccessAsync(ClaimsPrincipal caller, CancellationToken cancellationToken = default)
		=> Task.FromResult(caller.Identity?.IsAuthenticated == true ? LogQueryAccess.All : LogQueryAccess.None);
}
