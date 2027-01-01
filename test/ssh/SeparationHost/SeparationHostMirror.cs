// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Resume;
using GoldBull.Ssh.Resume.Server;
using GoldBull.Ssh.Server.Features;

/// <summary>
/// Registers what a server under test registered beside the library's own, as named by its arguments. A subsystem here
/// writes back what it reads, and a channel is accepted and closed.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SeparationHostMirror
{
	private const string OWNER = "tests";
	private const string WITH = "--with=";
	private const string WITHOUT = "--without=";

	/// <summary>Applies the arguments of a test host.</summary>
	/// <param name="builder">The server.</param>
	/// <param name="args">The arguments of the program.</param>
	/// <exception cref="ArgumentException">Thrown when an argument names something this program cannot register.</exception>
	public static void Apply(ISshServerBuilder builder, string[] args)
	{
		string[] added = [.. args.Where(static arg => arg.StartsWith(WITH, StringComparison.Ordinal)).Select(static arg => arg[WITH.Length..])];
		string[] removed = [.. args.Where(static arg => arg.StartsWith(WITHOUT, StringComparison.Ordinal)).Select(static arg => arg[WITHOUT.Length..])];

		foreach (string line in added)
		{
			(string category, string name) = Split(line);

			switch (category)
			{
				case "subsystem":
					builder.ConfigureChannels(channels => channels.AddSubsystem(OWNER, new Echo(name)));
					break;
				case "request":
					(string channelType, string request) = Split(name);
					builder.ConfigureChannels(channels => channels.AddChannelRequestHandler(OWNER, new Granted(channelType, request)));
					break;
				case "global":
					builder.ConfigureChannels(channels => channels.AddGlobalRequestHandler(OWNER, new Granted("", name)));
					break;
				case "middleware":
					// A network process runs no middleware and so never makes one: making this one fails the request.
					builder.AddMiddleware(OWNER, name, static _ => throw new InvalidOperationException("A network process made a middleware."));
					break;
				case "session-channel":
					builder.ConfigureChannels(channels => channels.AddChannelHandler(OWNER, new ClosedSession(name)));
					break;
				case "channel" when name == SshResumeNames.EXTENSION:
					// The codec and what it announces; the monitor keeps the sessions.
					_ = builder.AddSessionResumeServer(OWNER);
					break;
				case "channel":
					builder.ConfigureChannels(channels => channels.AddChannelHandler(OWNER, new Closed(name)));
					break;
				case "cipher" when name == UnprotectedCipher.NONE:
					builder.ConfigureAlgorithms(UnprotectedCipher.WithoutConfidentiality);
					break;
				case "cipher":
					builder.ConfigureAlgorithms(UnprotectedCipher.EncryptedWithoutIntegrity);
					break;
				case "compression" when name == SshZlibCompression.Zlib.Name:
					builder.ConfigureAlgorithms(static algorithms => algorithms.AddCompression(OWNER, SshZlibCompression.Zlib));
					break;
				case "mac" when !added.Any(static other => other.StartsWith("cipher ", StringComparison.Ordinal)):
					builder.ConfigureAlgorithms(UnprotectedCipher.WithoutIntegrity);
					break;
				case "mac":
					// Registered with its cipher.
					break;
				default:
					throw new ArgumentException($"This program cannot register {line}.", nameof(args));
			}
		}

		foreach (string line in removed)
		{
			(string category, string name) = Split(line);
			builder.ConfigureAlgorithms(algorithms => Remove(algorithms, category, name));
		}
	}

	private static (string Category, string Name) Split(string line)
	{
		int space = line.IndexOf(' ', StringComparison.Ordinal);

		return (line[..space], line[(space + 1)..]);
	}

	private static void Remove(ISshAlgorithmsBuilder algorithms, string category, string name) => _ = category switch
	{
		"key-exchange" => algorithms.RemoveKeyExchange(OWNER, name),
		"public-key" => algorithms.RemovePublicKeyAlgorithm(OWNER, name),
		"cipher" => algorithms.RemoveCipher(OWNER, name),
		"mac" => algorithms.RemoveMac(OWNER, name),
		"compression" => algorithms.RemoveCompression(OWNER, name),
		_ => throw new ArgumentException($"This program cannot remove a {category}.", nameof(category)),
	};

	private sealed class Echo(string name) : ISshSubsystem
	{
		public string Name => name;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);

			await using (channel.ConfigureAwait(false))
			{
				await channel.Stream.CopyToAsync(channel.Stream, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private sealed class Granted(string channelType, string requestName) : ISshChannelRequestHandler, ISshGlobalRequestHandler
	{
		public string ChannelType => channelType;

		public string RequestName => requestName;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(true);

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshRequestReply(Succeeded: true, Data: default));
	}

	private sealed class ClosedSession(string type) : ISshServerSessionChannelHandler
	{
		public string ChannelType => type;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			ISshChannel channel = await request.AcceptAsync(options: null, cancellationToken).ConfigureAwait(false);
			await channel.DisposeAsync().ConfigureAwait(false);
		}
	}

	private sealed class Closed(string type) : ISshChannelHandler
	{
		public string ChannelType => type;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			ISshChannel channel = await request.AcceptAsync(options: null, cancellationToken).ConfigureAwait(false);
			await channel.DisposeAsync().ConfigureAwait(false);
		}
	}
}
