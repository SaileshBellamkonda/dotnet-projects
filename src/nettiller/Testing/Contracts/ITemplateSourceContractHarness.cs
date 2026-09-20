// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="ITemplateSource"/> supplies to <see cref="TemplateSourceContractScenarios"/>: the source, the content it holds, and a way to make an empty one.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the source side of the seam only: the names it lists and the streams it opens. What an engine does with the content (parse it, refuse a name it does not know) belongs to the engine, which has its
/// own tests. The harness is created for one scenario and disposed after it, so it can own a directory or a stream of its own.
/// </para>
/// </remarks>
public interface ITemplateSourceContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the source.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	TemplateSourceContractCapabilities Capabilities { get; }

	/// <summary>Gets the source under test, as the package registers it.</summary>
	/// <value>The source; it is shared by every call of the scenario, as the container shares it.</value>
	ITemplateSource Source { get; }

	/// <summary>Gets the content that <see cref="Source"/> holds, by the name of the resource.</summary>
	/// <value>
	/// The bytes of each resource that the harness knows, by name. It is empty when the harness does not know the content, and the scenarios then compare the streams of the source with one another and nothing else. A name
	/// that is not in it is not judged.
	/// </value>
	IReadOnlyDictionary<string, byte[]> Contents { get; }

	/// <summary>Makes a source of the same implementation that holds nothing.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns a source that lists no name. It is called only when <see cref="TemplateSourceContractCapabilities.CanBeEmpty"/> is <see langword="true"/>.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<ITemplateSource> CreateEmptySourceAsync(CancellationToken cancellationToken);
}
