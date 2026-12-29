// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Extensions.Experimental.PreAuthentication;
using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Extensions.Experimental;

/// <summary>
/// Turns pre-authentication on: a shared secret is proved in the identification lines before any SSH message.
/// Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// A server sends a new challenge in the comment of its line, and closes the connection without an SSH message when the
/// comment of the client does not answer it. Failures count against the address. A client waits for the server's line
/// before it sends its own; a server that sends no challenge gets no answer and is connected to all the same, since the
/// proof says nothing about the server.
/// </para>
/// <para>
/// A client and a server of one name in one container each have their own side and their own secret.
/// </para>
/// <para>
/// Specification: draft-gutmann-ssh-preauth-06 sections 2.1, 3 and 7.
/// </para>
/// </remarks>
public static class SshPreAuthenticationBuilderExtensions
{
	// GoldBull design: the draft gives no minimum.
	// Gap EXP-G26.
	private const int SHORTEST_SECRET = 16;

	/// <summary>Requires the proof on a server, or gives it on a client.</summary>
	/// <typeparam name="TBuilder">A client or a server builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The assembly or package that turns it on.</param>
	/// <param name="configure">Sets the secret.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when the owner is blank, or the builder is of neither a client nor a server.
	/// </exception>
	public static TBuilder UsePreAuthentication<TBuilder>(this TBuilder builder, string owner, Action<SshPreAuthenticationOptions> configure)
		where TBuilder : ISshBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentNullException.ThrowIfNull(configure);

		if (builder.Role is not (SshBuilderRole.Client or SshBuilderRole.Server))
		{
			throw new ArgumentException("Pre-authentication is turned on for a client or for a server.", nameof(builder));
		}

		bool isServer = builder.Role == SshBuilderRole.Server;

		// The settings of one name would give a client and a server of that name one secret, the later one.
		string settingsName = $"{builder.Name ?? Options.DefaultName}#{(isServer ? "server" : "client")}";
		OptionsBuilder<SshPreAuthenticationOptions> options = builder.Services.AddOptions<SshPreAuthenticationOptions>(settingsName);
		options.Configure(configure);

		// Judged where the extension is made, which a server does as it starts and a client as it first connects.
		options.Validate(static settings => settings.Secret.Length >= SHORTEST_SECRET, "The secret of pre-authentication is at least 16 bytes.");

		return builder.ConfigureTransport(transport => transport.AddExtension(owner, SshPreAuthentication.NAME, services => new SshPreAuthentication(
			isServer,
			services.GetRequiredService<IOptionsMonitor<SshPreAuthenticationOptions>>().Get(settingsName).Secret.ToArray())));
	}
}
