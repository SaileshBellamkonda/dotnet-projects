// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>Workflow steps that hash, authenticate, sign and verify data with keys the host configures.</summary>
public interface ICryptoSteps
{
	/// <summary>Hashes data with SHA-2.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a digest.</returns>
	/// <exception cref="StepFailureException">The data is not valid for its encoding or passes the limit.</exception>
	[Step(Name = "Crypto/Hash", Version = "V1", Label = "Hash data",
		Description = "Makes a SHA-256, SHA-384 or SHA-512 digest of data.", ConnectionsMarked = true)]
	Task<CryptoHashResultV1> HashV1Async(CryptoHashRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Makes a message authentication code with a configured key.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the code.</returns>
	/// <exception cref="StepFailureException">The key is unknown, is not a MAC key or cannot be read, or the data is not valid or passes the limit.</exception>
	[Step(Name = "Crypto/Hmac", Version = "V1", Label = "Make an HMAC",
		Description = "Makes an HMAC of data with a configured key.", ConnectionsMarked = true)]
	Task<CryptoHmacResultV1> HmacV1Async(CryptoHmacRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Checks a message authentication code in fixed time.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether the code fits.</returns>
	/// <exception cref="StepFailureException">The key is unknown, is not a MAC key or cannot be read, or the data is not valid or passes the limit.</exception>
	[Step(Name = "Crypto/VerifyHmac", Version = "V1", Label = "Check an HMAC",
		Description = "Checks an HMAC of data with a configured key.", ConnectionsMarked = true)]
	Task<CryptoVerifyResultV1> VerifyHmacV1Async(CryptoVerifyHmacRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Signs data with a configured private key.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the signature.</returns>
	/// <exception cref="StepFailureException">The key is unknown, is not a signing key, cannot be read or does not fit the algorithm, or the data is not valid or passes the limit.</exception>
	[Step(Name = "Crypto/Sign", Version = "V1", Label = "Sign data",
		Description = "Signs data with a configured private key.", ConnectionsMarked = true)]
	Task<CryptoSignResultV1> SignV1Async(CryptoSignRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Checks a signature with a configured public key.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether the signature fits.</returns>
	/// <exception cref="StepFailureException">The key is unknown, is not a verification key, cannot be read or does not fit the algorithm, or the data is not valid or passes the limit.</exception>
	[Step(Name = "Crypto/Verify", Version = "V1", Label = "Check a signature",
		Description = "Checks a signature of data with a configured public key.", ConnectionsMarked = true)]
	Task<CryptoVerifyResultV1> VerifyV1Async(CryptoVerifyRequestV1 request, CancellationToken cancellationToken = default);
}
