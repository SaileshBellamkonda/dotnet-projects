// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Testing;

[PublicAPI]
public static class TestSession
{
	private static readonly ConcurrentDictionary<string, Dictionary<string, string>> _stages = new();

	public static readonly string TempDirectoryPath = Path.Combine(Path.GetTempPath(), "gb-berth-tests", Guid.NewGuid().ToString("D"));

	static TestSession()
	{
		Directory.CreateDirectory(TempDirectoryPath);
	}

	public static string GetImageFromDockerfile(string relativeFilePath = "Dockerfile", string stage = "")
	{
		string absoluteFilePath = Path.GetFullPath(relativeFilePath);

		Dictionary<string, string> stages = _stages.GetOrAdd(absoluteFilePath, filePath => new DockerfileParser(filePath).Parse());

		if (stages.TryGetValue(stage, out string? image))
		{
			return image;
		}

		throw new InvalidOperationException($"Stage '{stage}' not found in Dockerfile.");
	}
}
