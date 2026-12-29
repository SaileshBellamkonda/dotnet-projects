// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>A folder of the worker that a test allows and that is removed afterwards.</summary>
internal sealed class TemporaryFolder : IDisposable
{
	public string Root { get; } = Directory.CreateTempSubdirectory("ftp-steps-").FullName;

	public string PathOf(string name) => Path.Combine(Root, name);

	public string Write(string name, string content)
	{
		string path = PathOf(name);
		File.WriteAllText(path, content);
		return path;
	}

	public void Dispose() => Directory.Delete(Root, recursive: true);
}
