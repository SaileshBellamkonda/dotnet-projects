// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Testing;

internal sealed class DockerfileParser
{
	private readonly string _filePath;

	public DockerfileParser(string filePath)
	{
		_filePath = Path.GetFullPath(filePath);

		if (!File.Exists(_filePath))
		{
			throw new FileNotFoundException($"Dockerfile '{_filePath}' not found.");
		}
	}

	public Dictionary<string, string> Parse()
	{
		const StringSplitOptions options = StringSplitOptions.RemoveEmptyEntries;

		const string imageGroup = "image";

		var separator = new[] { " AS ", " As ", " aS ", " as " };

		var lines = File.ReadAllLines(_filePath)
			.Select(line => line.Trim())
			.Where(line => !string.IsNullOrEmpty(line))
			.Where(line => !line.StartsWith('#'))
			.ToArray();

		var fromMatches = lines
			.Select(line => RegexPatterns.DockerfileFromLine().Match(line))
			.Where(match => match.Success)
			.ToArray();

		var stages = fromMatches
			.Select(match => new
			{
				Stage = match.Value.Split(separator, options).Skip(1).FirstOrDefault(string.Empty),
				Image = match.Groups[imageGroup].Value,
			})
			.ToDictionary(
				item => item.Stage,
				item => item.Image,
				StringComparer.OrdinalIgnoreCase);

		return stages;
	}
}
