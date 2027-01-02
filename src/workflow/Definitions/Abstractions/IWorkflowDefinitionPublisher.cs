// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>Validates, publishes and retires the workflow definitions of one task hub.</summary>
/// <remarks>A caller can publish and retire only what their name patterns allow them to start.</remarks>
public interface IWorkflowDefinitionPublisher
{
	/// <summary>Checks a document as a publication would, and stores nothing.</summary>
	/// <param name="name">The requested name of the definition.</param>
	/// <param name="source">The JSON document.</param>
	/// <param name="caller">Who asks.</param>
	/// <param name="cancellationToken">A token to observe while checking.</param>
	/// <returns>A task completing with all problems found, empty when the document can be published.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/>, <paramref name="source"/> or <paramref name="caller"/> is <see langword="null"/>.</exception>
	Task<IReadOnlyList<DefinitionProblem>> ValidateAsync(string name, string source, DefinitionCaller caller, CancellationToken cancellationToken = default);

	/// <summary>Publishes a new version of a definition.</summary>
	/// <param name="name">The requested name of the definition.</param>
	/// <param name="source">The JSON document.</param>
	/// <param name="caller">Who asks.</param>
	/// <param name="cancellationToken">A token to observe while publishing.</param>
	/// <returns>A task completing with the stored version, or with the problems that refused it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/>, <paramref name="source"/> or <paramref name="caller"/> is <see langword="null"/>.</exception>
	Task<DefinitionResult> PublishAsync(string name, string source, DefinitionCaller caller, CancellationToken cancellationToken = default);

	/// <summary>Retires a version, so that no new run starts on it.</summary>
	/// <param name="name">The name of the definition.</param>
	/// <param name="version">The version.</param>
	/// <param name="caller">Who asks.</param>
	/// <param name="cancellationToken">A token to observe while retiring.</param>
	/// <returns>A task completing with the retired version, or with the problems that refused the call.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="caller"/> is <see langword="null"/>.</exception>
	Task<DefinitionResult> RetireAsync(string name, int version, DefinitionCaller caller, CancellationToken cancellationToken = default);
}
