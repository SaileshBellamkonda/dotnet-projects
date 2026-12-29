// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net.Security;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Authentication.Gssapi.Doubles;

/// <summary>Waits for a task that a test has abandoned, however it ends.</summary>
internal static class Ending
{
	public static async Task OfAsync(Task task) => await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
}

/// <summary>Adds GSS key exchange as the preferred method, so that two peers of the libraries choose it.</summary>
internal static class GssRegistration
{
	public static Action<ISshAlgorithmsBuilder> Preferred(ISshGssMechanism mechanism) => algorithms =>
	{
		algorithms.AddGssKeyExchange(GssServerHost.OWNER, mechanism);
		algorithms.UpdateAlgorithmOrder(
			GssServerHost.OWNER,
			SshAlgorithmCategory.KeyExchange,
			static names => [.. names.OrderByDescending(static name => name.StartsWith("gss-", StringComparison.Ordinal))]);
	};
}

/// <summary>The object identifiers the tests use, DER encoded (RFC 4462 section 3.2).</summary>
internal static class Oids
{
	public static readonly byte[] KerberosV5 = [0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x12, 0x01, 0x02, 0x02];
	public static readonly byte[] Unknown = [0x06, 0x03, 0x2A, 0x03, 0x04];
	public static readonly byte[] Other = [0x06, 0x03, 0x2A, 0x03, 0x05];
	public static readonly byte[] Spnego = [0x06, 0x06, 0x2B, 0x06, 0x01, 0x05, 0x05, 0x02];
}

/// <summary>How the contexts of a test behave. Tokens are <c>c1</c>, <c>s1</c>, <c>c2</c> and so on.</summary>
internal sealed record GssScript
{
	/// <summary>Gets the number of tokens the client sends.</summary>
	public int Rounds { get; init; } = 2;

	/// <summary>Gets a value indicating whether the client is complete when it makes its last token.</summary>
	public bool ClientCompletesWithToken { get; init; }

	public bool Integrity { get; init; } = true;

	public bool Mutual { get; init; } = true;

	public string Principal { get; init; } = "alice@EXAMPLE.COM";

	/// <summary>Gets the error of the first step of a server.</summary>
	public SshGssError? ServerError { get; init; }

	/// <summary>Gets the error of a client's step.</summary>
	public SshGssError? ClientError { get; init; }

	/// <summary>Gets how many tokens a client makes before <see cref="ClientError"/>; none by default.</summary>
	public int ClientTokensBeforeError { get; init; }
}

/// <summary>A context that follows a <see cref="GssScript"/> and makes integrity codes with a shared test key.</summary>
internal sealed class GssContextDouble(bool server, GssScript script) : ISshGssContext
{
	private int _tokens;

	/// <summary>Gets the token a failed step sends.</summary>
	public static byte[] ErrorToken { get; } = "error token"u8.ToArray();

	public bool IsCompleted { get; private set; }

	public bool HasIntegrity => script.Integrity;

	public bool HasMutualAuthentication => script.Mutual;

	public string? PeerName => !IsCompleted ? null : server ? script.Principal : "host/server.example.com@EXAMPLE.COM";

	public bool IsDisposed { get; private set; }

	/// <summary>Gets the integrity code a context makes over the bytes.</summary>
	public static byte[] Code(ReadOnlySpan<byte> data) => HMACSHA256.HashData("test context key"u8, data);

	public SshGssStep ProcessToken(ReadOnlySpan<byte> inputToken)
	{
		Assert.False(IsDisposed, "A disposed context was used.");
		Assert.False(IsCompleted, "A completed context was stepped.");
		SshGssError? error = server ? script.ServerError : _tokens >= script.ClientTokensBeforeError ? script.ClientError : null;

		if (error is not null)
		{
			return new SshGssStep { Error = error, OutputToken = ErrorToken };
		}

		string expected = _tokens == 0 && !server ? string.Empty : server ? $"c{_tokens + 1}" : $"s{_tokens}";

		if (Encoding.ASCII.GetString(inputToken) != expected)
		{
			return new SshGssStep { Error = new SshGssError { Message = "The token is not the expected one." } };
		}

		return server ? ServerStep() : ClientStep();
	}

	public byte[] ComputeIntegrityCode(ReadOnlySpan<byte> data) =>
		IsCompleted && script.Integrity ? Code(data) : throw new InvalidOperationException("The context protects no integrity.");

	public bool VerifyIntegrityCode(ReadOnlySpan<byte> data, ReadOnlySpan<byte> integrityCode) =>
		integrityCode.SequenceEqual(ComputeIntegrityCode(data));

	public void Dispose() => IsDisposed = true;

	private SshGssStep ClientStep()
	{
		if (_tokens == script.Rounds)
		{
			IsCompleted = true;

			return new SshGssStep();
		}

		_tokens++;
		IsCompleted = script.ClientCompletesWithToken && _tokens == script.Rounds;

		return new SshGssStep { OutputToken = Encoding.ASCII.GetBytes($"c{_tokens}") };
	}

	private SshGssStep ServerStep()
	{
		_tokens++;
		IsCompleted = _tokens == script.Rounds;

		return IsCompleted && script.ClientCompletesWithToken
			? new SshGssStep()
			: new SshGssStep { OutputToken = Encoding.ASCII.GetBytes($"s{_tokens}") };
	}
}

/// <summary>A mechanism whose contexts follow a script, and which records what was asked of it.</summary>
internal sealed class GssMechanismDouble(GssScript? script = null, byte[]? oid = null) : ISshGssMechanism
{
	private readonly GssScript _script = script ?? new GssScript();

	/// <summary>Gets how the contexts after the first behave; <see langword="null"/> keeps the script.</summary>
	public GssScript? Later { get; init; }

	public ReadOnlyMemory<byte> Oid { get; } = oid ?? Oids.KerberosV5;

	public ConcurrentQueue<SshGssClientContextOptions> ClientOptions { get; } = new();

	public ConcurrentQueue<GssContextDouble> ClientContexts { get; } = new();

	public ConcurrentQueue<GssContextDouble> ServerContexts { get; } = new();

	public ISshGssContext CreateClientContext(SshGssClientContextOptions options)
	{
		ClientOptions.Enqueue(options);
		GssContextDouble context = new(server: false, ClientContexts.IsEmpty ? _script : Later ?? _script);
		ClientContexts.Enqueue(context);

		return context;
	}

	public ISshGssContext CreateServerContext()
	{
		GssContextDouble context = new(server: true, ServerContexts.IsEmpty ? _script : Later ?? _script);
		ServerContexts.Enqueue(context);

		return context;
	}
}

/// <summary>The negotiate API of the platform, which records the options it is given.</summary>
internal sealed class PlatformDouble(GssScript? script = null) : ISshNegotiatePlatform
{
	private readonly GssScript _script = script ?? new GssScript();

	public ConcurrentQueue<NegotiateAuthenticationClientOptions> ClientOptions { get; } = new();

	public ConcurrentQueue<NegotiateAuthenticationServerOptions> ServerOptions { get; } = new();

	public ISshGssContext CreateClient(NegotiateAuthenticationClientOptions options)
	{
		ClientOptions.Enqueue(options);

		return new GssContextDouble(server: false, _script);
	}

	public ISshGssContext CreateServer(NegotiateAuthenticationServerOptions options)
	{
		ServerOptions.Enqueue(options);

		return new GssContextDouble(server: true, _script);
	}
}

/// <summary>A policy that lets each principal in as one user.</summary>
internal sealed class MapperDouble : ISshGssPrincipalMapper
{
	private readonly Dictionary<string, string> _users = new(StringComparer.Ordinal) { ["alice@EXAMPLE.COM"] = "alice" };

	public ValueTask<string?> MapAsync(string principal, string requestedUserName, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(
			_users.TryGetValue(principal, out string? user) && (requestedUserName.Length == 0 || requestedUserName == user) ? user : null);
}
