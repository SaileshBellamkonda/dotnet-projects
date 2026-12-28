// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>A temporary folder with an allowed root below it, and room for files next to that root.</summary>
internal sealed class AttachmentFolder : IDisposable
{
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("goldbull-mail-");

	public AttachmentFolder() => Allowed = _folder.CreateSubdirectory("allowed").FullName;

	/// <summary>Gets the folder to configure as an allowed root.</summary>
	public string Allowed { get; }

	/// <summary>Writes a file below the allowed root and returns its path.</summary>
	public string Inside(string name, byte[] content) => Write(Path.Combine(Allowed, name), content);

	/// <summary>Writes a file beside the allowed root and returns its path.</summary>
	public string Outside(string name, byte[] content) => Write(Path.Combine(_folder.FullName, name), content);

	public void Dispose() => _folder.Delete(recursive: true);

	private static string Write(string path, byte[] content)
	{
		File.WriteAllBytes(path, content);
		return path;
	}
}
