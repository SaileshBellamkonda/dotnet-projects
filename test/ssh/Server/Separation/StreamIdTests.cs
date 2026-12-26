// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Data, credit and close pass only for identifiers the authority issued; anything else ends the connection.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StreamIdTests : IAsyncDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Endpoint _endpoint = new();
	private AuthorityHarness? _harness;

	public StreamIdTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public async ValueTask DisposeAsync()
	{
		if (_harness is not null)
		{
			await _harness.DisposeAsync();
		}

		_endpoint.Dispose();
		_timeout.Dispose();
	}

	// An issued identifier reaches its stream and no other.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-026")]
	public async Task IssuedIdentifier_ReachesItsStream()
	{
		SshInProcessAuthority authority = await StartAsync();
		SshAuthorityStreamId stream = authority.Issue(_endpoint);

		await authority.WriteAsync(stream, new byte[] { 1, 2, 3 }, Token);

		Assert.Equal([1, 2, 3], _endpoint.Written);
		Assert.False(authority.Violated.IsCompleted);
	}

	// A number the authority never gave is a forged one; nothing reaches any stream and the connection ends.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-027")]
	public async Task ForgedIdentifier_IsRefusedAndEndsTheConnection()
	{
		SshInProcessAuthority authority = await StartAsync();
		SshAuthorityStreamId issued = authority.Issue(_endpoint);
		SshAuthorityStreamId forged = new(issued.Value + 1);

		SshDisconnectedException refused = await Assert.ThrowsAsync<SshDisconnectedException>(
			async () => await authority.WriteAsync(forged, new byte[] { 1 }, Token));

		AssertEnded(authority, refused);

		// Nothing more passes afterwards, not even for an identifier that was issued.
		_ = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await authority.WriteAsync(issued, new byte[] { 2 }, Token));
		Assert.Empty(_endpoint.Written);
	}

	// An identifier is never taken again once its stream is closed.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-028")]
	public async Task ClosedIdentifier_IsRefusedAndEndsTheConnection()
	{
		SshInProcessAuthority authority = await StartAsync();
		SshAuthorityStreamId stream = authority.Issue(_endpoint);
		await authority.CloseAsync(stream);

		SshDisconnectedException refused = await Assert.ThrowsAsync<SshDisconnectedException>(
			async () => await authority.WriteAsync(stream, new byte[] { 1 }, Token));

		AssertEnded(authority, refused);
		Assert.True(_endpoint.Disposed);
		Assert.Empty(_endpoint.Written);
	}

	// A write beyond the limit is not taken, so no side can make the authority hold it.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-029")]
	public async Task OversizedData_IsRefusedAndEndsTheConnection()
	{
		SshInProcessAuthority authority = await StartAsync();
		SshAuthorityStreamId stream = authority.Issue(_endpoint);

		SshDisconnectedException refused = await Assert.ThrowsAsync<SshDisconnectedException>(
			async () => await authority.WriteAsync(stream, new byte[SshAuthorityStreams.LARGEST_DATA + 1], Token));

		AssertEnded(authority, refused);
		Assert.Empty(_endpoint.Written);
	}

	// A session identifier the authority never gave ends the connection, as a stream one does.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-030")]
	public async Task ForgedSession_IsRefusedAndEndsTheConnection()
	{
		SshInProcessAuthority authority = await StartAsync();

		SshDisconnectedException refused = Assert.Throws<SshDisconnectedException>(
			() => authority.HasProgram(new SshAuthorityProgramId(1)));

		AssertEnded(authority, refused);
	}

	// A connection that is closing has nothing that would close what it took afterwards.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-038")]
	public async Task ClosingAuthority_TakesNoStream()
	{
		SshInProcessAuthority authority = await StartAsync();
		authority.Close();

		_ = Assert.Throws<InvalidOperationException>(() => authority.Issue(_endpoint));
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-039")]
	public async Task DisposedAuthority_ClosesItsStreams()
	{
		SshInProcessAuthority authority = await StartAsync();
		_ = authority.Issue(_endpoint);

		authority.Dispose();

		Assert.True(_endpoint.Disposed);
	}

	private static void AssertEnded(SshInProcessAuthority authority, SshDisconnectedException refused)
	{
		Assert.Equal(SshDisconnectReason.ProtocolError, refused.DisconnectReason);
		Assert.Equal(SshAuthorityState.Closing, authority.State);
		Assert.True(authority.Violated.IsCompleted);
	}

	private async Task<SshInProcessAuthority> StartAsync()
	{
		_harness = await AuthorityHarness.ConnectAsync(
			registry => new SshServerAuthenticationSettings
			{
				Methods = [new SshServerHostBasedMethod(registry, new HostRules(static _ => true))],
			},
			Token);
		await _harness.AuthenticateAsync(Token);

		return _harness.Authority;
	}

	private sealed class Endpoint : ISshForwardedConnection, IDisposable
	{
		private readonly MemoryStream _written = new();

		public byte[] Written => _written.ToArray();

		public bool Disposed { get; private set; }

		public SshForwardingEndpoint? Originator => null;

		public Stream Stream => _written;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask DisposeAsync()
		{
			Disposed = true;

			return ValueTask.CompletedTask;
		}

		public void Dispose() => _written.Dispose();
	}
}
