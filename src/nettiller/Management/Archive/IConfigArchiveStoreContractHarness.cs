// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// What an implementation of <see cref="IConfigArchiveStore"/> supplies to <see cref="ConfigArchiveStoreContractScenarios"/>.
/// </summary>
/// <remarks>
/// A harness is created for one scenario and disposed after it, so it can own a directory or a connection of its own.
/// </remarks>
public interface IConfigArchiveStoreContractHarness : IAsyncDisposable
{
	/// <summary>Gets the store under test.</summary>
	/// <value>A store that holds no version when the scenario starts.</value>
	IConfigArchiveStore Store { get; }

	/// <summary>Gets the cap that <see cref="Store"/> was made with, as <see cref="ConfigArchiveOptions.MaxTextChars"/> gives it.</summary>
	/// <value>At least 256 characters. A small cap keeps the scenario of the cap cheap.</value>
	int MaxTextChars { get; }

	/// <summary>Gets a version id of the form that the store gives out, which it has given to no version.</summary>
	/// <value>The id. The form of an id is the choice of the store, so the harness names one.</value>
	string UnknownVersionId { get; }
}
