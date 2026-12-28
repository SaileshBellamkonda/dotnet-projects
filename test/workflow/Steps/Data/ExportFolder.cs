// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data;

/// <summary>A temporary folder of one test: <see cref="Allowed"/> is the configured root of the step, <see cref="Outside"/> is beside it.</summary>
internal sealed class ExportFolder : IDisposable
{
	private readonly string _base = Directory.CreateTempSubdirectory("db-export-").FullName;

	public ExportFolder()
	{
		Allowed = Directory.CreateDirectory(Path.Join(_base, "allowed")).FullName;
		Outside = Directory.CreateDirectory(Path.Join(_base, "outside")).FullName;
	}

	public string Allowed { get; }

	public string Outside { get; }

	/// <summary>Gets a path below the allowed root.</summary>
	public string File(string name) => Path.Join(Allowed, name);

	/// <summary>Gets the names of everything below the allowed root, so that a test sees a temporary file that was left behind.</summary>
	public string[] Written()
		=> [.. Directory.EnumerateFileSystemEntries(Allowed, "*", SearchOption.AllDirectories)
			.Select(entry => Path.GetRelativePath(Allowed, entry))
			.Order(StringComparer.Ordinal)];

	public void Dispose() => Directory.Delete(_base, recursive: true);
}
