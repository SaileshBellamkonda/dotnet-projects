// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Images;

public sealed class IgnoreFileTest
{
	[Theory]
	[ClassData(typeof(IgnoreFileFixture))]
	public void AcceptOrDenyNonRecursivePatterns(IgnoreFile ignoreFile, string path, bool expected)
	{
		ArgumentNullException.ThrowIfNull(ignoreFile);

		Assert.Equal(expected, ignoreFile.Accepts(path));
	}
}
