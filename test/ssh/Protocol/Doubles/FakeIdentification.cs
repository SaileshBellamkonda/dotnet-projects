// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH010 // The hooks are what these test.

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>An identification extension that does what a test says.</summary>
internal sealed class FakeIdentification(string name = "fake-identification") : ISshIdentificationExtension, ISshIdentificationHandshake
{
	public string Name => name;

	public Action Create { get; init; } = static () => { };

	public Func<SshIdentification?, ValueTask<string?>> Comment { get; init; } = static _ => ValueTask.FromResult<string?>("probe");

	public Func<SshIdentification, ValueTask<bool>> Accepts { get; init; } = static _ => ValueTask.FromResult(true);

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => null;

	public ISshIdentificationHandshake CreateHandshake()
	{
		Create();

		return this;
	}

	public ValueTask<string?> GetCommentAsync(SshIdentification? peer, CancellationToken cancellationToken = default) => Comment(peer);

	public ValueTask<bool> AcceptsAsync(SshIdentification peer, CancellationToken cancellationToken = default) => Accepts(peer);
}

/// <summary>A preference that does what a test says.</summary>
internal sealed class FakePreference(string name = "fake-preference") : ISshAlgorithmPreference
{
	public string Name => name;

	public string? Indicator { get; init; } = "prefer@example.com";

	public Func<IReadOnlyList<string>, IReadOnlyList<string>, bool> Applies { get; init; } = static (_, _) => true;

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => null;

	public string? GetIndicator(bool isServer) => Indicator;

	public bool ServerOrderApplies(IReadOnlyList<string> clientNames, IReadOnlyList<string> serverNames) => Applies(clientNames, serverNames);
}
