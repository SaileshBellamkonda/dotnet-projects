// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Windows;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Public test methods carry this attribute.")]
[PublicAPI]
public sealed class SkipOnLinuxEngineAttribute : FactAttribute
{
	private static readonly bool _isLinuxEngineEnabled = DockerCli.PlatformIsEnabled(DockerCli.DockerPlatform.Linux);

	public SkipOnLinuxEngineAttribute(
		[CallerFilePath][CanBeNull] string? sourceFilePath = null,
		[CallerLineNumber] int sourceLineNumber = -1)
		: base(sourceFilePath, sourceLineNumber)
	{
		if (_isLinuxEngineEnabled)
		{
			Skip = "Docker Windows engine is not available.";
		}
	}
}
