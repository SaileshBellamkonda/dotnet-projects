#nullable enable

using System;

using GoldBull.Berth.Runtimes.Cli;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Cli;

/// <summary>
/// Covers the failure for a setting that a runtime cannot apply.
/// </summary>
public sealed class RuntimeSettingNotSupportedExceptionTest
{
	/// <summary>
	/// The message names the runtime and the setting, and says whether another runtime can apply it.
	/// </summary>
	[Fact]
	public void MessageNamesRuntimeAndSetting()
	{
		RuntimeSettingNotSupportedException elsewhere = new("wslc", new SettingRejection("HostConfig.Privileged", SupportedByAnotherRuntime: true));
		RuntimeSettingNotSupportedException nowhere = new("wslc", new SettingRejection("HostConfig.CapAdd", SupportedByAnotherRuntime: false));

		Assert.IsAssignableFrom<NotSupportedException>(elsewhere);
		Assert.Equal("The 'wslc' runtime cannot apply the setting 'HostConfig.Privileged'. Another runtime can.", elsewhere.Message);
		Assert.Equal("The 'wslc' runtime cannot apply the setting 'HostConfig.CapAdd'.", nowhere.Message);
	}
}
