// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests;

using System.Diagnostics.CodeAnalysis;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Public test methods carry this attribute.")]
[PublicAPI]
public sealed class SkipOnLinuxEngineAttribute : FactAttribute
{
	private static readonly bool IsLinuxEngineEnabled = DockerCli.PlatformIsEnabled(DockerCli.DockerPlatform.Linux);

	public SkipOnLinuxEngineAttribute(
		[CallerFilePath][CanBeNull] string? sourceFilePath = null,
		[CallerLineNumber] int sourceLineNumber = -1)
		: base(sourceFilePath, sourceLineNumber)
	{
		if (IsLinuxEngineEnabled)
		{
			Skip = "Docker Windows engine is not available.";
		}
	}
}
