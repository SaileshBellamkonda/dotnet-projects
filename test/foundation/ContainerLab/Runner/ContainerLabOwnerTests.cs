// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.ContainerLab.Runner;

namespace GoldBull.ContainerLab.Runner;

/// <summary>Tests of <see cref="ContainerLabOwner"/>, which need no Docker engine.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabOwnerTests
{
	/// <summary>Verifies that this process is not taken for gone.</summary>
	[Fact]
	public void IsGone_ForThisProcess_ReturnsFalse() => Assert.False(ContainerLabOwner.IsGone(ContainerLabOwner.Current));

	/// <summary>Verifies that an ID that now belongs to a process with another start time counts as gone.</summary>
	[Fact]
	public void IsGone_ForAProcessIdThatAnotherProcessHas_ReturnsTrue()
	{
		using Process current = Process.GetCurrentProcess();
		string earlier = string.Create(CultureInfo.InvariantCulture, $"{ContainerLabOwner.Machine};{current.Id};{current.StartTime.ToUniversalTime().AddHours(-1).Ticks}");

		Assert.True(ContainerLabOwner.IsGone(earlier));
	}

	/// <summary>Verifies that an owner of another place, or a name that is not one, is never taken for gone.</summary>
	/// <param name="owner">The name.</param>
	[Theory]
	[InlineData("elsewhere/windows;1;1")]
	[InlineData("")]
	[InlineData("a;b;c")]
	[InlineData("only-two;1")]
	public void IsGone_ForAnOwnerItCannotJudge_ReturnsFalse(string owner) => Assert.False(ContainerLabOwner.IsGone(owner));
}

