// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>What the front end tests share: a separated server, a user's key and a command.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class FrontEndHarness
{
	public const string USER = "alice";
	public const string COMMAND = "carried there and back";

	private const string HOST = "GoldBull.Ssh.SeparationHost";

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The signer owns the key it is given.")]
	public static SshEcdsaPrivateKey UserKey() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	// The switch is set back to its default, which the runs over the remote authority change for every host.
	public static void Separate(ISshServerBuilder builder)
	{
		builder.Services.Configure<SshServerOptions>(static options => options.PumpInProcessCarriers = false);
		builder.Services.Configure<SshServerSeparationOptions>(static options =>
		{
			options.Enabled = true;
			options.KeepsIdentity = true;
			options.Command = new SshNetworkCommand(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? HOST + ".exe" : HOST), []);
		});
	}

	public static SshCredentialSet Credentials(SshEcdsaPrivateKey key) =>
		new() { Methods = [new SshPublicKeyAuthenticationMethod(key)] };

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes what it makes.")]
	public static StoreClient Client(QueueListener listener, SshPublicKey hostKey) =>
		new(listener, new MemoryKnownHosts(
			new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = hostKey }));

	// The test command writes its command line back and ends.
	public static async Task<string> RunAsync(ISshConnection connection, CancellationToken cancellationToken)
	{
		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: cancellationToken);
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command(COMMAND), cancellationToken));
		using MemoryStream output = new();
		await session.Stream.CopyToAsync(output, cancellationToken);

		return Encoding.UTF8.GetString(output.ToArray());
	}
}

/// <summary>A carrier that says its client has an address.</summary>
internal sealed class ClaimingCarrier(ISshCarrier inner, EndPoint claimed) : ISshCarrier
{
	public Stream Stream => inner.Stream;

	public EndPoint? RemoteEndPoint => claimed;

	public EndPoint? LocalEndPoint => inner.LocalEndPoint;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

	public ValueTask DisposeAsync() => inner.DisposeAsync();
}
