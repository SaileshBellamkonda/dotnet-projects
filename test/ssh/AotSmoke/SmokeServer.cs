// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Ssh.Algorithms;
using GoldBull.Ssh.Certificates.Types;
using GoldBull.Ssh.Certificates.X509;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Protocol.Packets;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.AotSmoke;

/// <summary>
/// The server library on the loopback interface, with keys made for the run. It runs no program: its one command copies
/// its input. It grants its one user every path below a temporary folder and every forwarding.
/// </summary>
internal sealed class SmokeServer : IAsyncDisposable, ISshCommandHandler, ISshPasswordVerifier, ISshAuthorizationPolicy, ISshForwardingPolicy, ISshPathPolicy
{
	public const string OWNER = "smoke";
	public const string USER = "smoke";

	private readonly ServiceProvider _provider;
	private readonly Listener _listener = new();
	private readonly List<IDisposable> _keys = [];
	private readonly List<SshPublicKey> _hostKeys = [];
	private bool _stopped;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The private keys made here are kept and disposed with the server.")]
	private SmokeServer()
	{
		Root = Directory.CreateTempSubdirectory("ssh-aot-smoke-").FullName;
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.ConfigureAlgorithms(AddAlgorithms);
		builder.UseListener(OWNER, _listener);

		// The run makes many connections from one address in a moment, which the default defence takes for an attack.
		builder.UpdateDefenceOptions(OWNER, static defence => defence.MaximumNewConnectionsPerSecondPerSource = 1000);

		ISshPrivateKey nistP256 = Keep(SshEcdsaKeyType.NistP256.Generate());
		AddHostKey(builder, "p256", nistP256);
		AddHostKey(builder, "p384", Keep(SshEcdsaKeyType.NistP384.Generate()));
		AddHostKey(builder, "p521", Keep(SshEcdsaKeyType.NistP521.Generate()));
		AddHostKey(builder, "rsa", Keep(new SshRsaPrivateKey(RSA.Create(3072))));
		AddHostKey(builder, "certificate", Keep(Certified(Keep(SshEcdsaKeyType.NistP256.Generate()), nistP256)));
		AddX509HostKey(builder);

		services.AddSingleton(Trace);
		MiddlewareSteps.Register(builder);
		builder.UsePasswordVerifier(OWNER, this);
		builder.AddAuthorizationPolicy(OWNER, "smoke", this);
		builder.AddPathPolicy(OWNER, "smoke", this);
		builder.ConfigureForwarding(forwarding => forwarding.AddTcpForwarding(OWNER).AddForwardingPolicy(OWNER, "smoke", this));
		builder.UseCommandHandler(OWNER, this);
		builder.ConfigureChannels(channels => channels
			.AddSftpServer(OWNER, static options => options.Enabled = true)
			.UseSftpLocalFileSystem(OWNER, Root));
		builder.ConfigureGovernance(governance => governance.AddAuditTrail(OWNER).AddAuditSink(OWNER, "smoke", Audit));
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Gets the folder SFTP serves.</summary>
	public string Root { get; }

	/// <summary>Gets what the middleware of the server ran.</summary>
	public MiddlewareTrace Trace { get; } = new();

	/// <summary>Gets the composed middleware pipelines of the server.</summary>
	public SshServerMiddlewarePipelines Middleware => _provider.GetRequiredService<SshServerMiddlewarePipelines>();

	/// <summary>Gets what keeps the audit events.</summary>
	public AuditRecorder Audit { get; } = new();

	public int Port => _listener.Port;

	public string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

	/// <summary>Gets the public halves of the host keys, the certificate and the X.509 chain among them.</summary>
	public IReadOnlyList<SshPublicKey> HostKeys => _hostKeys;

	/// <summary>Registers every algorithm package on a client or a server.</summary>
	/// <param name="algorithms">The algorithms.</param>
	public static void AddAlgorithms(ISshAlgorithmsBuilder algorithms)
	{
		algorithms
			.AddLegacyAlgorithms(OWNER)
			.AddMlDsa(OWNER)
			.AddCompositeSignatures(OWNER)
			.AddPureMlKem(OWNER)
			.AddCertificates(OWNER)
			.AddX509Algorithms(OWNER)
			.AddCompression(OWNER, SshZlibCompression.Delayed);
	}

	public static async Task<SmokeServer> StartAsync(CancellationToken cancellationToken)
	{
		SmokeServer server = new();
		server._provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in server._provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		await server._listener.Listening.WaitAsync(cancellationToken);

		return server;
	}

	/// <summary>Stops the server, which hands the queued audit events to the sink.</summary>
	/// <returns>A task that completes when the server has stopped.</returns>
	public async Task StopAsync()
	{
		if (_stopped)
		{
			return;
		}

		_stopped = true;

		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true));
		}

		await _provider.DisposeAsync();
	}

	public async ValueTask DisposeAsync()
	{
		await StopAsync();

		foreach (IDisposable key in _keys)
		{
			key.Dispose();
		}

		Directory.Delete(Root, recursive: true);
	}

	ValueTask<SshPasswordVerification> ISshPasswordVerifier.VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken) =>
		ValueTask.FromResult(new SshPasswordVerification
		{
			Status = attempt.UserName == USER && attempt.Password.Span.SequenceEqual(Password) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
		});

	ValueTask<SshPasswordVerification> ISshPasswordVerifier.ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

	ValueTask<SshAuthorizationDecision> ISshAuthorizationPolicy.AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken) =>
		ValueTask.FromResult(SshAuthorizationDecision.Allow);

	ValueTask<SshForwardingDecision> ISshForwardingPolicy.AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken) =>
		ValueTask.FromResult(SshForwardingDecision.Allow);

	ValueTask<SshAuthorizationDecision> ISshPathPolicy.AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken) =>
		ValueTask.FromResult(SshAuthorizationDecision.Allow);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	ValueTask<ISshSessionProgram> ISshCommandHandler.StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken) =>
		ValueTask.FromResult<ISshSessionProgram>(new Copy(session));

	// The host certificate of the run, signed by one of the run's keys: nonce, the key's own fields, then what the authority says.
	private static SshCertificatePrivateKey Certified(ISshPrivateKey host, ISshPrivateKey authority)
	{
		SshPublicKey key = host.PublicKey;
		ArrayBufferWriter<byte> blob = new();
		SshDataWriter writer = new(blob);
		writer.WriteString(key.KeyType + "-cert");
		writer.WriteString(RandomNumberGenerator.GetBytes(32));
		blob.Write(key.Blob.Span[(sizeof(uint) + key.KeyType.Length)..]);
		writer = new SshDataWriter(blob);
		writer.WriteUInt64(1);
		writer.WriteUInt32((uint)SshCertificateRole.Host);
		writer.WriteString("smoke host");
		ArrayBufferWriter<byte> principals = new();
		new SshDataWriter(principals).WriteString(IPAddress.Loopback.ToString());
		writer.WriteString(principals.WrittenSpan);
		writer.WriteUInt64(0);
		writer.WriteUInt64(ulong.MaxValue);
		writer.WriteString(string.Empty);
		writer.WriteString(string.Empty);
		writer.WriteString(string.Empty);
		writer.WriteString(authority.PublicKey.Blob.Span);
		ValueTask<ReadOnlyMemory<byte>> signing = authority.SignAsync("ecdsa-sha2-nistp256", blob.WrittenMemory.ToArray());
		ReadOnlyMemory<byte> signature = signing.IsCompletedSuccessfully
			? signing.Result
			: throw new InvalidOperationException("A key in memory signs at once.");
		writer = new SshDataWriter(blob);
		writer.WriteString(signature.Span);

		return new SshCertificatePrivateKey(SshCertificate.Parse(blob.WrittenMemory.ToArray()), host);
	}

	private void AddX509HostKey(ISshServerBuilder builder)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new("CN=smoke host", key, HashAlgorithmName.SHA256);
		X509Certificate2 certificate = Keep(request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)));
		ISshPrivateKey signer = Keep(new SshEcdsaPrivateKey(certificate.GetECDsaPrivateKey()!));
		AddHostKey(builder, "x509", new SshX509Signer("x509v3-ecdsa-sha2-nistp256", [certificate], signer));
	}

	private T Keep<T>(T item)
		where T : IDisposable
	{
		_keys.Add(item);

		return item;
	}

	private void AddHostKey(ISshServerBuilder builder, string name, ISshSigner key)
	{
		builder.AddHostKey(OWNER, name, key);
		_hostKeys.Add(key.PublicKey);
	}

	private sealed class Copy : ISshSessionProgram
	{
		public Copy(ISshServerSession session) => Completion = RunAsync(session);

		public Task<SshSessionExit> Completion { get; }

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		private static async Task<SshSessionExit> RunAsync(ISshServerSession session)
		{
			await Task.Yield();
			await session.Channel.Stream.CopyToAsync(session.Channel.Stream);
			await session.Channel.CompleteWritesAsync();

			return new SshSessionExit { ExitStatus = 0 };
		}
	}

	internal sealed class Listener : ISshServerListenerFactory
	{
		private readonly TaskCompletionSource _listening = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Listening => _listening.Task;

		public int Port { get; private set; }

		public async ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default)
		{
			SshServerListenOptions options = new() { Port = 0 };
			options.Addresses.Add(IPAddress.Loopback.ToString());
			ISshServerListener listener = await new SshTcpServerListenerFactory(options).ListenAsync(cancellationToken);
			Port = ((IPEndPoint)listener.LocalEndPoint!).Port;
			_listening.TrySetResult();

			return listener;
		}
	}
}
