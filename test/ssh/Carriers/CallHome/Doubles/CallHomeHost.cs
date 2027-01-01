// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Threading.Channels;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Carriers.CallHome.Doubles;

/// <summary>A call home listener with the client library, fed with connections by the test.</summary>
internal sealed class CallHomeHost : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	public CallHomeHost(SshCallHomeListenerOptions options, Action<ISshClientBuilder>? configure = null)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
		Listener = new SshCallHomeListener(options, _provider.GetRequiredService<ISshCarrierClient>(), Source);
	}

	public CallSource Source { get; } = new();

	public SshCallHomeListener Listener { get; }

	public async ValueTask DisposeAsync()
	{
		await Listener.DisposeAsync();
		await _provider.DisposeAsync();
	}
}

/// <summary>Where the connections of the test arrive.</summary>
internal sealed class CallSource : ISshCallHomeCarrierListener
{
	private readonly Channel<ISshCarrier> _calls = System.Threading.Channels.Channel.CreateUnbounded<ISshCarrier>();

	public EndPoint? LocalEndPoint => null;

	/// <summary>Makes a connection from <paramref name="address"/> and returns the caller's end.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The listener owns its end and the test the other.")]
	public InMemoryCarrier Dial(IPAddress address)
	{
		(InMemoryCarrier caller, InMemoryCarrier accepted) = InMemoryCarrier.CreatePair(clientEndPoint: new IPEndPoint(address, 40000));
		Feed(accepted);

		return caller;
	}

	public void Feed(ISshCarrier accepted) => _calls.Writer.TryWrite(accepted);

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			return await _calls.Reader.ReadAsync(cancellationToken);
		}
		catch (ChannelClosedException)
		{
			// What the contract of a listener says of a disposed one.
			throw new ObjectDisposedException(nameof(CallSource));
		}
	}

	public ValueTask DisposeAsync()
	{
		_calls.Writer.TryComplete();

		return ValueTask.CompletedTask;
	}
}

/// <summary>A registered server's entry, as a consumer writes it.</summary>
internal static class Registration
{
	/// <summary>Registers <paramref name="server"/> by its pinned key, with the password it accepts.</summary>
	public static SshConnectionIdentity Of(PeerSshServer server, string name) =>
		Of(name, server.AcceptedPassword, new PinnedKey(server.HostKey, name));

	public static SshConnectionIdentity Of(string name, string password, ISshHostKeyVerifier verifier) => new()
	{
		HostName = name,
		UserName = PeerSshServer.USER,
		HostTrust = new SshHostTrust { Verifier = verifier },
		Credentials = new SshCredentialSet { Methods = [new PasswordMethod(password)] },
	};

	/// <summary>A password method as a consumer would supply one (RFC 4252 section 8).</summary>
	private sealed class PasswordMethod(string password) : ISshClientAuthenticationMethod
	{
		public string Name => "password";

		public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality | SshTransportProtections.Integrity;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
		{
			await context.SendRequestAsync(new PeerDataWriter().WriteBoolean(false).WriteString(password).ToArray(), cancellationToken);
			await context.ReceiveAsync(cancellationToken);
		}
	}
}

/// <summary>Trusts one key for one name; any other key is what <paramref name="otherwise"/> says.</summary>
internal sealed class PinnedKey(SshPublicKey key, string name, SshHostKeyDecision otherwise = SshHostKeyDecision.Unknown) : ISshHostKeyVerifier
{
	/// <summary>Gets what each question was about.</summary>
	public ConcurrentQueue<SshHostKeyContext> Asked { get; } = new();

	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		Asked.Enqueue(context);
		bool pinned = context.HostName == name && context.HostKey.Blob.Span.SequenceEqual(key.Blob.Span);

		return ValueTask.FromResult(new SshHostKeyVerification { Decision = pinned ? SshHostKeyDecision.Trusted : otherwise });
	}
}
