// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The names of what a server serves, which the monitor and the network process must agree on.</summary>
/// <remarks>
/// <para>
/// Each line is a kind, a space and a name: the algorithms and key types of the registry, the subsystems and the channel
/// types. The order of registration does not count, since the monitor alone negotiates.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal static class SshServerManifest
{
	// A message about a difference stays short, however much the other side sent.
	private const int NAMED = 20;
	private const int LONGEST_NAME = 80;

	/// <summary>Gets the lines of one server, sorted and each once.</summary>
	/// <param name="provider">The services of the server.</param>
	/// <param name="name">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The lines.</returns>
	public static IReadOnlyList<string> Of(IServiceProvider provider, string? name)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ISshRegistry registry = name is null ? provider.GetRequiredService<ISshRegistry>() : provider.GetRequiredKeyedService<ISshRegistry>(name);

		IEnumerable<string> lines =
		[
			.. registry.KeyExchanges.Names.Select(static item => "key-exchange " + item),
			.. registry.PublicKeyAlgorithms.Names.Select(static item => "public-key " + item),
			.. registry.Ciphers.Names.Select(static item => "cipher " + item),
			.. registry.Macs.Names.Select(static item => "mac " + item),
			.. registry.Compressions.Names.Select(static item => "compression " + item),
			.. registry.KeyTypes.Names.Select(static item => "key-type " + item),
			.. SshServerSettings.Serving<ISshSubsystem>(provider, name).Select(static item => "subsystem " + item.Name),
			.. SshServerSettings.Serving<ISshChannelHandler>(provider, name).Select(static item => "channel " + item.ChannelType),
		];

		return [.. lines.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
	}

	public static byte[] Encode(IReadOnlyList<string> lines) => Encoding.UTF8.GetBytes(string.Join('\n', lines));

	/// <summary>Says how the lines of a network process differ from those of the monitor.</summary>
	/// <param name="monitor">The lines of the monitor.</param>
	/// <param name="network">What the network process sent.</param>
	/// <returns>The difference, or <see langword="null"/> when there is none.</returns>
	public static string? Difference(IReadOnlyList<string> monitor, ReadOnlySpan<byte> network)
	{
		string[] theirs = Encoding.UTF8.GetString(network).Split('\n', StringSplitOptions.RemoveEmptyEntries);
		string[] missing = [.. monitor.Except(theirs, StringComparer.Ordinal)];
		string[] extra = [.. theirs.Except(monitor, StringComparer.Ordinal)];

		return missing.Length == 0 && extra.Length == 0
			? null
			: string.Create(CultureInfo.InvariantCulture, $"Missing in the network process: {Named(missing)}. Only in the network process: {Named(extra)}.");
	}

	private static string Named(string[] lines)
	{
		if (lines.Length == 0)
		{
			return "nothing";
		}

		string named = string.Join(", ", lines.Take(NAMED).Select(Printable));

		return lines.Length > NAMED ? named + ", and more" : named;
	}

	// The text comes from another process and goes to a log.
	private static string Printable(string line) =>
		string.Concat(line.Take(LONGEST_NAME).Select(static character => character is >= ' ' and <= '~' ? character : '?'));
}
