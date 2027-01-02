// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace GoldBull.Web.GrpcTest;

/// <summary>
/// A sample authentication of the search routes, not for production: a request with the configured key in the
/// <c>x-search-key</c> header is the one caller of the sample, who may search but not read sensitive data. A real host
/// authenticates its users, with JWT bearer tokens for example.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the service provider.")]
internal sealed class SampleSearchKeyAuthentication(
	IOptionsMonitor<AuthenticationSchemeOptions> options,
	ILoggerFactory logger,
	UrlEncoder encoder,
	IConfiguration configuration)
	: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
	/// <summary>The name of the scheme.</summary>
	public const string SCHEME = "SampleSearchKey";

	/// <summary>The name of the request header that carries the key.</summary>
	private const string HEADER_NAME = "x-search-key";

	/// <inheritdoc/>
	protected override Task<AuthenticateResult> HandleAuthenticateAsync()
	{
		string? expected = configuration["LogSearch:ApiKey"];
		string? supplied = Request.Headers[HEADER_NAME];
		if (string.IsNullOrEmpty(expected)
			|| supplied is null
			|| !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(expected)))
		{
			return Task.FromResult(AuthenticateResult.NoResult());
		}

		ClaimsIdentity identity = new([new Claim("sub", "sample-reader"), new Claim("scope", LogMgmtApiPolicyNames.READ)], SCHEME);

		return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SCHEME)));
	}
}

/// <summary>
/// A sample authorizer, not for production: every authenticated caller may read the entries of the sample application.
/// A real host derives the applications from who the caller is.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the service provider.")]
internal sealed class SampleLogQueryAuthorizer(IConfiguration configuration) : ILogQueryAuthorizer
{
	/// <inheritdoc/>
	public Task<LogQueryAccess> GetAccessAsync(ClaimsPrincipal caller, CancellationToken cancellationToken = default)
		=> Task.FromResult(LogQueryAccess.To([Guid.Parse(configuration.GetRequiredSection("GlobalConfig:AppId").Value!)]));
}
