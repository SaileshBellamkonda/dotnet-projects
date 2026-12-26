// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System.Diagnostics.CodeAnalysis;

	using GoldBull.Berth.Images;
	using GoldBull.Berth.Tests.Fixtures;

	using Xunit;

	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "xUnit and the code under test pass the arguments.")]
	public sealed class IgnoreFileTest
	{
		[Theory]
		[ClassData(typeof(IgnoreFileFixture))]
		public void AcceptOrDenyNonRecursivePatterns(IgnoreFile ignoreFile, string path, bool expected)
		{
			Assert.Equal(expected, ignoreFile.Accepts(path));
		}
	}
}
