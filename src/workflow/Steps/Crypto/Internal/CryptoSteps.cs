// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Crypto.Internal;

/// <summary>The implementation of <see cref="ICryptoSteps"/>.</summary>
/// <param name="options">The options of this registration.</param>
/// <param name="secrets">Reads the keys.</param>
/// <param name="logger">Where a failed step is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed partial class CryptoSteps(
	CryptoStepOptions options,
	IConnectionSecrets secrets,
	ILogger<CryptoSteps>? logger = null,
	IMeterFactory? meterFactory = null) : ICryptoSteps
{
	// A key is read as this setting of a connection definition that has the name of the key
	private const string SECRET_SETTING = "Secret";

	private const string KEY_TYPE = "crypto-key";

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <inheritdoc/>
	public Task<CryptoHashResultV1> HashV1Async(CryptoHashRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Crypto/Hash", "crypto_hash", () => Task.FromResult(Hash(request)), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<CryptoHmacResultV1> HmacV1Async(CryptoHmacRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Crypto/Hmac", "crypto_hmac", () => HmacAsync(request, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<CryptoVerifyResultV1> VerifyHmacV1Async(CryptoVerifyHmacRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Crypto/VerifyHmac", "crypto_verify_hmac", () => VerifyHmacAsync(request, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<CryptoSignResultV1> SignV1Async(CryptoSignRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Crypto/Sign", "crypto_sign", () => SignAsync(request, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<CryptoVerifyResultV1> VerifyV1Async(CryptoVerifyRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Crypto/Verify", "crypto_verify", () => VerifyAsync(request, cancellationToken), cancellationToken);
	}

	private async Task<CryptoSignResultV1> SignAsync(CryptoSignRequestV1 request, CancellationToken cancellationToken)
	{
		CryptoSignatures.Scheme scheme = CryptoSignatures.SchemeOf(request.Algorithm);
		byte[] data = CryptoCodec.ReadData(request.Data, request.DataEncoding, options.MaxInputBytes);
		string pem = await ReadSecretAsync(request.Key, CryptoKeyUsage.Sign, cancellationToken).ConfigureAwait(false);
		byte[] signature = CryptoSignatures.Sign(scheme, request.Key, pem, data);
		return new CryptoSignResultV1(CryptoCodec.Write(signature, request.OutputEncoding));
	}

	private async Task<CryptoVerifyResultV1> VerifyAsync(CryptoVerifyRequestV1 request, CancellationToken cancellationToken)
	{
		CryptoSignatures.Scheme scheme = CryptoSignatures.SchemeOf(request.Algorithm);
		byte[] data = CryptoCodec.ReadData(request.Data, request.DataEncoding, options.MaxInputBytes);
		string pem = await ReadSecretAsync(request.Key, CryptoKeyUsage.Verify, cancellationToken).ConfigureAwait(false);
		return new CryptoVerifyResultV1(CryptoSignatures.Verify(scheme, request.Key, pem, data, request.Signature, request.SignatureEncoding));
	}

	private CryptoHashResultV1 Hash(CryptoHashRequestV1 request)
	{
		HashAlgorithmName hash = CryptoCodec.HashName(request.Algorithm);
		byte[] data = CryptoCodec.ReadData(request.Data, request.DataEncoding, options.MaxInputBytes);
		return new CryptoHashResultV1(CryptoCodec.Write(CryptographicOperations.HashData(hash, data), request.OutputEncoding));
	}

	private async Task<CryptoHmacResultV1> HmacAsync(CryptoHmacRequestV1 request, CancellationToken cancellationToken)
	{
		HashAlgorithmName hash = CryptoCodec.HashName(request.Algorithm);
		byte[] data = CryptoCodec.ReadData(request.Data, request.DataEncoding, options.MaxInputBytes);
		byte[] mac = await MacAsync(request.Key, data, hash, cancellationToken).ConfigureAwait(false);
		return new CryptoHmacResultV1(CryptoCodec.Write(mac, request.OutputEncoding));
	}

	private async Task<CryptoVerifyResultV1> VerifyHmacAsync(CryptoVerifyHmacRequestV1 request, CancellationToken cancellationToken)
	{
		HashAlgorithmName hash = CryptoCodec.HashName(request.Algorithm);
		byte[] data = CryptoCodec.ReadData(request.Data, request.DataEncoding, options.MaxInputBytes);
		byte[] expected = await MacAsync(request.Key, data, hash, cancellationToken).ConfigureAwait(false);
		try
		{
			byte[] given = new byte[expected.Length];
			bool valid = CryptoCodec.TryRead(request.Mac, request.MacEncoding, given, out int written)
				&& CryptographicOperations.FixedTimeEquals(expected, given.AsSpan(0, written));
			return new CryptoVerifyResultV1(valid);
		}
		finally
		{
			// The right code of data that came with a wrong one would let the next caller pass
			CryptographicOperations.ZeroMemory(expected);
		}
	}

	private async Task<byte[]> MacAsync(string? name, byte[] data, HashAlgorithmName hash, CancellationToken cancellationToken)
	{
		string secret = await ReadSecretAsync(name, CryptoKeyUsage.Mac, cancellationToken).ConfigureAwait(false);
		byte[] key = CryptoCodec.ReadKey(secret) ?? throw Unreadable(name);
		try
		{
			return CryptographicOperations.HmacData(hash, key, data);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(key);
		}
	}

	// The name of a request is not repeated until it is known to be configured: a key put there by mistake would be kept
	private async Task<string> ReadSecretAsync(string? name, CryptoKeyUsage usage, CancellationToken cancellationToken)
	{
		if (name is null || !options.Keys.TryGetValue(name, out CryptoKeyOptions? entry))
		{
			throw Refusal.Because("The request names a key that is not configured.");
		}

		if (entry.Usage != usage)
		{
			throw Refusal.Because($"The key '{name}' is not a {usage} key.");
		}

		ConnectionDefinition definition = new()
		{
			Name = name,
			Type = KEY_TYPE,
			Settings = new Dictionary<string, string> { [SECRET_SETTING] = entry.Secret },
		};

		string? secret;
		try
		{
			secret = await secrets.ReadAsync(definition, SECRET_SETTING, cancellationToken).ConfigureAwait(false);
		}
		catch (ConnectionException)
		{
			throw Unreadable(name);
		}

		return string.IsNullOrEmpty(secret) ? throw Unreadable(name) : secret;
	}

	private static StepFailureException Unreadable(string? name) => Refusal.Because($"The key '{name}' cannot be read.");

	private async Task<TResult> RunAsync<TResult>(string step, string instrument, Func<Task<TResult>> run, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>($"step.{instrument}.active");
		_meter.CreateCounter<long>($"step.{instrument}.runs").Add(1);
		active.Add(1);
		try
		{
			return await run().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>($"step.{instrument}.failures").Add(1);

			// The message of another exception can quote a reference or a value, so only its type goes on
			StepFailureException failure = exception switch
			{
				StepFailureException refused => refused,
				_ => Refusal.Because($"{step} failed with {exception.GetType().Name}."),
			};
			if (logger is not null)
			{
				LogFailedStep(logger, step, failure.Message);
			}

			throw failure;
		}
		finally
		{
			active.Add(-1);
		}
	}

	[LoggerMessage(EventId = 1901, Level = LogLevel.Warning, Message = "{Step} failed: {Error}")]
	private static partial void LogFailedStep(ILogger logger, string step, string error);
}
