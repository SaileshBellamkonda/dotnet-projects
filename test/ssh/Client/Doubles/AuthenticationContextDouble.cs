// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>
/// What a method runs against: it keeps what the method sends and answers from a script, one request at a time, as a
/// server does (RFC 4252 section 5.1).
/// </summary>
internal sealed class AuthenticationContextDouble(params SshAuthenticationReply[] script) : ISshClientAuthenticationContext
{
	private readonly Queue<SshAuthenticationReply> _script = new(script);
	private bool _unanswered;

	public string UserName => TestServer.USER;

	public string ServiceName => "ssh-connection";

	public ReadOnlyMemory<byte> SessionId { get; } = RandomNumberGenerator.GetBytes(32);

	public SshTransportProtections Protection { get; init; } =
		SshTransportProtections.Confidentiality | SshTransportProtections.Integrity | SshTransportProtections.ServerAuthentication;

	public string HostName => TestServer.HOST;

	public int Port => 22;

	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions { get; init; } = ReadOnlyDictionary<string, ReadOnlyMemory<byte>>.Empty;

	public SshClientAuthenticationOptions Options { get; } = new();

	public IReadOnlyList<string> PublicKeyAlgorithms { get; init; } = [];

	/// <summary>Gets the only signature algorithms the client allows; <see langword="null"/> for all.</summary>
	public IReadOnlyList<string>? Allowed { get; init; }

	public bool AllowsKey(string algorithm, ReadOnlyMemory<byte> publicKey) => Allowed is null || Allowed.Contains(algorithm);

	/// <summary>
	/// Gets the answer given once the script has run out. Without one, asking for more fails the test: the exception is
	/// not one a method can give up with.
	/// </summary>
	public SshAuthenticationReply? Afterwards { get; init; }

	/// <summary>Gets the method fields of every request, in order.</summary>
	public List<byte[]> Requests { get; } = [];

	/// <summary>Gets every method message the client sent.</summary>
	public List<SshMessage> Sent { get; } = [];

	/// <summary>Gets how often a request was sent before the last one was answered.</summary>
	public int RequestsBeforeAnAnswer { get; private set; }

	public ValueTask SendRequestAsync(ReadOnlyMemory<byte> methodFields, CancellationToken cancellationToken = default)
	{
		if (_unanswered)
		{
			RequestsBeforeAnAnswer++;

			throw new InvalidOperationException("The last request has not been answered.");
		}

		_unanswered = true;
		Requests.Add(methodFields.ToArray());

		return ValueTask.CompletedTask;
	}

	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		Sent.Add(new SshMessage(message.Number, message.Body.ToArray()));

		return ValueTask.CompletedTask;
	}

	public async ValueTask<SshAuthenticationReply> ReceiveAsync(CancellationToken cancellationToken = default)
	{
		await Task.Yield();
		cancellationToken.ThrowIfCancellationRequested();

		if (!_script.TryDequeue(out SshAuthenticationReply? reply))
		{
			reply = Afterwards ?? throw new InvalidOperationException("The script holds no further answer.");
		}

		_unanswered = false;

		return reply;
	}

	/// <summary>Runs a method to its end.</summary>
	/// <returns>A task that returns what the method gave up with, or <see langword="null"/>.</returns>
	public async Task<SshException?> RunAsync(ISshClientAuthenticationMethod method, CancellationToken cancellationToken)
	{
		try
		{
			await method.AuthenticateAsync(this, cancellationToken);

			return null;
		}
		catch (SshException failure)
		{
			return failure;
		}
	}
}
