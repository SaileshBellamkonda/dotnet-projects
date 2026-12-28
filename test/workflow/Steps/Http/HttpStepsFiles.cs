// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Http;

/// <summary>A folder of a test with an allowed root in it, so that what lies outside the root can be looked at too.</summary>
internal sealed class HttpStepsFiles : IDisposable
{
	public HttpStepsFiles()
	{
		Base = Directory.CreateTempSubdirectory("goldbull-http-").FullName;
		Root = Directory.CreateDirectory(Path.Combine(Base, "root")).FullName;
	}

	public string Base { get; }

	public string Root { get; }

	/// <summary>Gets every file and folder below the base folder, so that a test sees what a step left behind.</summary>
	public string[] Entries => [.. Directory.EnumerateFileSystemEntries(Base, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

	public static void Link(string link, string target)
	{
		try
		{
			Directory.CreateSymbolicLink(link, target);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}
	}

	public void Dispose() => Directory.Delete(Base, recursive: true);
}
