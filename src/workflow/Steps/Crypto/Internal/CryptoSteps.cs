// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto.Internal;

/// <summary>The implementation of <see cref="ICryptoSteps"/>.</summary>
/// <param name="options">The options of this registration.</param>
/// <param name="secrets">Reads the keys.</param>
internal sealed class CryptoSteps(CryptoStepOptions options, IConnectionSecrets secrets) : ICryptoSteps
{
	/// <summary>Gets the options of this registration.</summary>
	internal CryptoStepOptions Options { get; } = options;

	/// <summary>Gets the reader of the keys.</summary>
	internal IConnectionSecrets Secrets { get; } = secrets;

	/// <inheritdoc/>
	public Task<CryptoHashResultV1> HashV1Async(CryptoHashRequestV1 request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<CryptoHmacResultV1> HmacV1Async(CryptoHmacRequestV1 request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<CryptoVerifyResultV1> VerifyHmacV1Async(CryptoVerifyHmacRequestV1 request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<CryptoSignResultV1> SignV1Async(CryptoSignRequestV1 request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<CryptoVerifyResultV1> VerifyV1Async(CryptoVerifyRequestV1 request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
