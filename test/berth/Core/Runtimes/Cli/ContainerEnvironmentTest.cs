#nullable enable

using System;
using System.IO;

using GoldBull.Berth.Runtimes.Cli;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Cli;

/// <summary>
/// Covers how the environment of a container is handed to a command.
/// </summary>
public sealed class ContainerEnvironmentTest
{
	/// <summary>
	/// Single-line values go into the env file exactly as they are.
	/// </summary>
	[Fact]
	public void SingleLineValuesGoIntoTheFile()
	{
		ContainerEnvironment environment = ContainerEnvironment.Create("docker", ["A=1", "B=x=y", "C=", "D= \"quoted\" ", "PATH=/bin"]);

		Assert.Equal(["A=1", "B=x=y", "C=", "D= \"quoted\" ", "PATH=/bin"], environment.FileLines);
		Assert.Empty(environment.PassedVariables);
	}

	/// <summary>
	/// Values and names that a line of an env file cannot hold are passed by name.
	/// </summary>
	[Fact]
	public void OtherValuesArePassedByName()
	{
		string longValue = new('x', 70_000);

		ContainerEnvironment environment = ContainerEnvironment.Create("docker", ["A=1\n2", "B=1\r2", "#C=3", " D=4", "E=" + longValue]);

		Assert.Empty(environment.FileLines);
		Assert.Equal(["A", "B", "#C", " D", "E"], environment.PassedVariables.Keys);
		Assert.Equal("1\n2", environment.PassedVariables["A"]);
		Assert.Equal(longValue, environment.PassedVariables["E"]);
	}

	/// <summary>
	/// The last assignment of a name wins, also when the assignments take different routes.
	/// </summary>
	[Fact]
	public void LastAssignmentWins()
	{
		ContainerEnvironment environment = ContainerEnvironment.Create("docker", ["A=1\n2", "A=3", "B=4", "B=5\n6"]);

		Assert.Equal(["A=3"], environment.FileLines);
		Assert.Equal("5\n6", Assert.Single(environment.PassedVariables).Value);
	}

	/// <summary>
	/// A variable that would change how the command itself runs, or one without a value, is rejected.
	/// </summary>
	/// <param name="assignment">The variable assignment.</param>
	[Theory]
	[InlineData("PATH=a\nb")]
	[InlineData("DOCKER_HOST=a\nb")]
	[InlineData("WSLENV=a\nb")]
	[InlineData("HOME")]
	[InlineData("=value")]
	public void UnusableAssignmentIsRejected(string assignment)
	{
		RuntimeSettingNotSupportedException exception = Assert.Throws<RuntimeSettingNotSupportedException>(() => ContainerEnvironment.Create("wslc", [assignment]));

		Assert.Equal("wslc", exception.RuntimeName);
		Assert.StartsWith("Env", exception.Setting.Name, StringComparison.Ordinal);
		Assert.False(exception.Setting.SupportedByAnotherRuntime);
	}

	/// <summary>
	/// The env file holds one line per variable, only its owner can read it, and disposing removes it.
	/// </summary>
	[Fact]
	public void EnvironmentFileIsPrivateAndTemporary()
	{
		string path;

		using (EnvironmentFile file = EnvironmentFile.Create(["A=ä", "B=2"]))
		{
			path = file.Path;

			Assert.Equal("A=ä\nB=2\n"u8.ToArray(), File.ReadAllBytes(path));

			if (!OperatingSystem.IsWindows())
			{
				Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
			}
		}

		Assert.False(File.Exists(path));
	}

	/// <summary>
	/// An assignment without a name or value may be a secret, so the exception does not repeat it.
	/// </summary>
	[Fact]
	public void RejectedAssignmentIsNotRepeated()
	{
		RuntimeSettingNotSupportedException exception = Assert.Throws<RuntimeSettingNotSupportedException>(() => ContainerEnvironment.Create("wslc", ["hunter2"]));

		Assert.DoesNotContain("hunter2", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", exception.Setting.Name, StringComparison.Ordinal);
	}

	/// <summary>
	/// A file that exists before the call is not the call's to delete.
	/// </summary>
	[Fact]
	public void ExistingFileIsKept()
	{
		string path = Path.GetTempFileName();

		try
		{
			Assert.Throws<IOException>(() => EnvironmentFile.Create(path, ["A=1"]));
			Assert.True(File.Exists(path));
		}
		finally
		{
			File.Delete(path);
		}
	}
}
