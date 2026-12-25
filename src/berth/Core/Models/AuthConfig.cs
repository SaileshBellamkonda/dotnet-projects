#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Holds the credentials of a container registry.
/// </summary>
[PublicAPI]
public sealed class AuthConfig
{
	/// <summary>
	/// Gets or sets the registry address.
	/// </summary>
	/// <value>The registry address. The default is <see langword="null" />.</value>
	public string? ServerAddress { get; set; }

	/// <summary>
	/// Gets or sets the user name.
	/// </summary>
	/// <value>The user name. The default is <see langword="null" />.</value>
	public string? Username { get; set; }

	/// <summary>
	/// Gets or sets the password.
	/// </summary>
	/// <value>The password. The default is <see langword="null" />.</value>
	public string? Password { get; set; }

	/// <summary>
	/// Gets or sets the identity token.
	/// </summary>
	/// <value>The identity token. The default is <see langword="null" />.</value>
	public string? IdentityToken { get; set; }
}
