// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="ISecretDecoder"/> supplies to <see cref="SecretDecoderContractScenarios"/>: the decoder, the references it knows with their values and some it does not know, and, when it can, a decoder whose
/// infrastructure fails.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the decoder side of the seam only: what a decoder answers for a reference. What the client does with the answer (an unknown scheme, a <see langword="null"/> or empty answer or an exception becomes a fixed
/// authentication failure, a value with a control character is refused) belongs to the client, which has its own tests. A failure message never carries a reference or a value.
/// </para>
/// <para>
/// The harness is created for one scenario and disposed after it, so it can own a directory or a connection of its own.
/// </para>
/// </remarks>
public interface ISecretDecoderContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the decoder.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	SecretDecoderContractCapabilities Capabilities { get; }

	/// <summary>Gets the decoder under test, as the package registers it.</summary>
	/// <value>The decoder; it is shared by every call of the scenario, as the container shares it.</value>
	ISecretDecoder Decoder { get; }

	/// <summary>Gets references that the decoder knows.</summary>
	/// <value>At least one reference with its value, and every value different from the others, so that an answer for the wrong reference is seen. A decoder answers the same value every time for such a reference. Every reference and every value is a text of eight characters or more that the message of an error does not contain by chance.</value>
	IReadOnlyList<KnownSecret> Known { get; }

	/// <summary>Gets references that the decoder does not know.</summary>
	/// <value>At least one reference that is not empty; the decoder answers <see langword="null"/> or an empty string for each, and does not throw.</value>
	IReadOnlyList<string> Unknown { get; }

	/// <summary>Creates a decoder of the same implementation whose infrastructure fails.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decoder, which fails for the references of <see cref="Known"/>; the harness disposes whatever it created for it. It is only called when <see cref="SecretDecoderContractCapabilities.CanFail"/> is <see langword="true"/>.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<ISecretDecoder> CreateDecoderWithFailingInfrastructureAsync(CancellationToken cancellationToken);
}
