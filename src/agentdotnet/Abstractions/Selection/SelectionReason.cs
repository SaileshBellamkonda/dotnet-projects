// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Selection;

/// <summary>
/// Specifies why a project was selected.
/// </summary>
public enum SelectionReason
{
	/// <summary>A file of the project changed.</summary>
	ProjectChanged,

	/// <summary>The project references a changed project, directly or through others.</summary>
	ReferencesChangedProject,

	/// <summary>A file that affects every project changed.</summary>
	BuildWideFile,

	/// <summary>A file that no project owns changed.</summary>
	UnownedFile,

	/// <summary>A file that the project declares as an input changed.</summary>
	DeclaredInput,

	/// <summary>The project declares that it runs for every change.</summary>
	AlwaysRun,

	/// <summary>The projects and their references could not all be read.</summary>
	IncompleteProjectMap,
}
