// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental intent grammar

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Tests of <see cref="DeviceIntentText"/>: the canonical line of an intent, what it refuses, the escape of parameter values and the bound.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceIntentTextTests
{
	/// <summary>
	/// Verifies the shape of the examples of the grammar, and that each result is valid.
	/// </summary>
	[Fact]
	public void Create_BuildsTheCanonicalLine()
	{
		// Act
		string[] lines =
		[
			DeviceIntentText.Create("echo", "edit-config", "/interfaces/interface[name=ge-0/0/1]"),
			DeviceIntentText.Create("echo", "commit-confirmed", null, ("timeout", "300")),
			DeviceIntentText.Create("echo", "set", "1.3.6.1.2.1.1.5.0", ("count", "1"), ("mode", "cold")),
			DeviceIntentText.Create("echo", "patch", "https://h.example.com:443/data/a@b"),
			DeviceIntentText.Create("echo", "get"),
		];

		// Assert
		Assert.Equal(
			[
				"echo edit-config /interfaces/interface[name=ge-0/0/1]",
				"echo commit-confirmed timeout=300",
				"echo set 1.3.6.1.2.1.1.5.0 count=1 mode=cold",
				"echo patch https://h.example.com:443/data/a@b",
				"echo get",
			],
			lines);
		Assert.All(lines, static line => Assert.True(DeviceIntentText.IsValid(line), line));
	}

	/// <summary>
	/// Verifies the one escape rule: space, quotes, equals, percent and every character outside ASCII are percent-encoded in a value, and characters outside ASCII also in a target.
	/// </summary>
	[Fact]
	public void Create_PercentEncodesWhatWouldBreakTheLine()
	{
		// Act
		string line = DeviceIntentText.Create("echo", "set", "/naïve", ("note", "a b=\"c'%\u00e9\U0001F600"));

		// Assert
		Assert.Equal("echo set /na%C3%AFve note=a%20b%3D%22c%27%25%C3%A9%F0%9F%98%80", line);
		Assert.True(DeviceIntentText.IsValid(line));
	}

	/// <summary>
	/// Verifies that a part that breaks the grammar is refused.
	/// </summary>
	/// <param name="protocol">The protocol.</param>
	/// <param name="verb">The verb.</param>
	/// <param name="target">The target.</param>
	/// <param name="key">The parameter name.</param>
	/// <param name="value">The parameter value.</param>
	[Theory]
	[InlineData("Echo", "get", "/a", "k", "v")]
	[InlineData("echo", "Get", "/a", "k", "v")]
	[InlineData("echo", "", "/a", "k", "v")]
	[InlineData("echo", "-get", "/a", "k", "v")]
	[InlineData("echo", "get", "/a?q=1", "k", "v")]
	[InlineData("echo", "get", "/a#f", "k", "v")]
	[InlineData("echo", "get", "https://user@h/a", "k", "v")]
	[InlineData("echo", "get", "https://user:pw@h", "k", "v")]
	[InlineData("echo", "get", "/a b", "k", "v")]
	[InlineData("echo", "get", "/a\u0001", "k", "v")]
	[InlineData("echo", "get", "/a\"b", "k", "v")]
	[InlineData("echo", "get", "", "k", "v")]
	[InlineData("echo", "get", "name=a", "k", "v")]
	[InlineData("echo", "get", "/a", "K", "v")]
	[InlineData("echo", "get", "/a", "", "v")]
	[InlineData("echo", "get", "/a", "k", "")]
	[InlineData("echo", "get", "/a", "k", "a\nb")]
	public void Create_RefusesABrokenPart(string protocol, string verb, string target, string key, string value)
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentException>(() => DeviceIntentText.Create(protocol, verb, target, (key, value)));
		Assert.False(DeviceIntentText.TryCreate(protocol, verb, target, out string? line, (key, value)));
		Assert.Null(line);
	}

	/// <summary>
	/// Verifies that null parts are refused and that a line over the bound is refused, while one at the bound is not.
	/// </summary>
	[Fact]
	public void Create_RefusesNullsAndTooLongALine()
	{
		// Arrange
		string longest = DeviceIntentText.Create("echo", "get", "/" + new string('a', 2048 - "echo get /".Length));

		// Act and Assert
		Assert.Equal(2048, longest.Length);
		Assert.True(DeviceIntentText.IsValid(longest));
		Assert.False(DeviceIntentText.IsValid(longest + "a"));
		Assert.False(DeviceIntentText.TryCreate("echo", "get", longest, out _));
		Assert.False(DeviceIntentText.TryCreate("echo", "get", "/" + new string('a', 2048), out _));
		Assert.Equal("echo set a=%2525", DeviceIntentText.Create("echo", "set", null, ("a", "%25")));
		_ = Assert.Throws<ArgumentNullException>(() => DeviceIntentText.Create(null!, "get"));
		_ = Assert.Throws<ArgumentNullException>(() => DeviceIntentText.Create("echo", null!));
		_ = Assert.Throws<ArgumentNullException>(() => DeviceIntentText.Create("echo", "get", null, null!));
		Assert.False(DeviceIntentText.TryCreate("echo", "get", "/a", out _, ("k", null!)));
	}

	/// <summary>
	/// Verifies that a line that is not canonical is not valid.
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("echo")]
	[InlineData("echo ")]
	[InlineData("echo get ")]
	[InlineData("echo  get")]
	[InlineData("Echo get")]
	[InlineData("echo Get")]
	[InlineData("echo get /a /b")]
	[InlineData("echo get k=v /a")]
	[InlineData("echo get /a?x")]
	[InlineData("echo get k=")]
	[InlineData("echo get k=a=b")]
	[InlineData("echo get k=%2")]
	[InlineData("echo get k=%zz")]
	[InlineData("echo get k='x'")]
	[InlineData("echo get k=é")]
	[InlineData("echo get /é")]
	public void IsValid_RefusesWhatCreateWouldNotBuild(string? line)
	{
		// Act and Assert
		Assert.False(DeviceIntentText.IsValid(line));
	}
}
