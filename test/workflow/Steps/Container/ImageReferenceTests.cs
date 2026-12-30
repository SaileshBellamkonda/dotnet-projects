// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container;

/// <summary>Which images an entry allows.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ImageReferenceTests
{
	[Theory]
	[InlineData("alpine:3.22", "alpine:3.22")]
	[InlineData("registry.example.com/team/tool:1.2", "registry.example.com/team/*:1.2")]
	[InlineData("registry.example.com/team/tool:1.2", "registry.example.com/team/tool:*")]
	[InlineData("localhost:5000/app:1", "localhost:5000/app:1")]
	[InlineData("app@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "app@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	public void AnAllowedImage_Matches(string image, string pattern)
	{
		Assert.True(ImageReference.IsPattern(pattern));
		Assert.True(ImageReference.Matches(image, pattern));
	}

	[Theory]
	[InlineData("alpine:3.23", "alpine:3.22")]
	[InlineData("alpine", "alpine:3.22")]
	[InlineData("docker.io/library/alpine:3.22", "alpine:3.22")]
	[InlineData("registry.example.com.evil.com/team/tool:1", "registry.example.com/team/tool:*")]
	[InlineData("evil.com/registry.example.com/team/tool:1", "registry.example.com/team/tool:*")]
	[InlineData("registryXexample.com/team/tool:1", "registry.example.com/team/tool:*")]
	[InlineData("registry.example.com/team/sub/tool:1", "registry.example.com/team/*:1")]
	[InlineData("registry.example.com/team/tool:1@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "registry.example.com/team/tool:*")]
	[InlineData("alpine:3.22\n", "alpine:3.22")]
	[InlineData("Registry.example.com/team/tool:1", "registry.example.com/team/tool:1")]
	public void AnotherImage_DoesNotMatch(string image, string pattern)
		=> Assert.False(ImageReference.IsImage(image) && ImageReference.Matches(image, pattern));

	[Theory]
	[InlineData("")]
	[InlineData("alpine")]
	[InlineData("*:1")]
	[InlineData("*.example.com/app:1")]
	[InlineData("registry.example.com/*/app:1")]
	[InlineData("registry.example.com/app")]
	[InlineData("app:1 ")]
	public void APatternThatAllowsTooMuch_OrNothing_IsNone(string pattern)
		=> Assert.False(ImageReference.IsPattern(pattern));
}
