// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>
/// The signed-in user an operation is made for. The server builds it from the sign-in; it is never taken from what a
/// caller sends.
/// </summary>
public sealed record DashboardPrincipal
{
	/// <summary>Initializes a new instance of the <see cref="DashboardPrincipal"/> class.</summary>
	/// <param name="issuer">The issuer of the subject claim.</param>
	/// <param name="subject">The value of the subject claim.</param>
	/// <param name="roles">The roles of the user, or <see langword="null"/> for none.</param>
	/// <param name="isAdministrator">Whether the user holds the role the host names for managing every dashboard.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="issuer"/> or <paramref name="subject"/> is empty, or the issuer is the name of the sign-in scheme <c>OpenIdConnect</c>, which names no identity provider.</exception>
	public DashboardPrincipal(string issuer, string subject, IReadOnlyList<string>? roles = null, bool isAdministrator = false)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(issuer);
		ArgumentException.ThrowIfNullOrWhiteSpace(subject);

		// Claims added from the user information carry the scheme name as their issuer: two providers would share owners.
		if (string.Equals(issuer, "OpenIdConnect", StringComparison.Ordinal))
		{
			throw new ArgumentException("The issuer is the sign-in scheme, not an identity provider.", nameof(issuer));
		}

		Issuer = issuer;
		Subject = subject;
		Roles = roles ?? [];
		IsAdministrator = isAdministrator;
	}

	/// <summary>Gets the issuer.</summary>
	/// <value>Part of the owner key.</value>
	public string Issuer { get; }

	/// <summary>Gets the subject.</summary>
	/// <value>Part of the owner key.</value>
	public string Subject { get; }

	/// <summary>Gets the roles.</summary>
	/// <value>Empty when the user has none.</value>
	public IReadOnlyList<string> Roles { get; }

	/// <summary>Gets a value indicating whether the user manages every dashboard.</summary>
	/// <value><see langword="false"/> unless the host names a role the user holds.</value>
	public bool IsAdministrator { get; }
}
