// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Script.Internal;

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Script;

/// <summary>Tests of <c>AddScriptSteps</c>: keyed and unkeyed registration, the defaults and the validation when the host starts.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddScriptSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		Assert.NotNull(provider.GetRequiredService<IScriptSteps>());
		Assert.Null(provider.GetKeyedService<IScriptSteps>(SERVICE_KEY));
	}

	[Fact]
	public void AddScriptSteps_WithAServiceKey_RegistersAKeyedService()
	{
		using ServiceProvider provider = Register(SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<IScriptSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<IScriptSteps>());
	}

	[Fact]
	public void ScriptStepOptions_Defaults_AllowNothing()
	{
		ScriptStepOptions options = new();
		ScriptCommandOptions command = new();

		Assert.Empty(options.Commands);
		Assert.Empty(options.AllowedWorkingRoots);
		Assert.Empty(options.InheritedEnvironment);
		Assert.Equal(TimeSpan.FromMinutes(5), options.DefaultTimeout);
		Assert.Equal(TimeSpan.FromHours(1), options.MaxTimeout);
		Assert.Equal(65_536, options.MaxOutputLength);
		Assert.False(command.AllowArguments);
		Assert.False(command.AllowStandardInput);
		Assert.Null(command.ArgumentPattern);
		Assert.Empty(command.FixedArguments);
		Assert.Empty(command.AllowedEnvironment);
	}

	[Theory]
	[InlineData("default")]
	[InlineData("maximum")]
	[InlineData("endless")]
	[InlineData("output")]
	[InlineData("root")]
	public void AddScriptSteps_UnusableOptions_FailAtStart(string broken)
		=> AssertFailsAtStart(options =>
		{
			switch (broken)
			{
				case "default":
					options.DefaultTimeout = TimeSpan.Zero;
					break;
				case "maximum":
					options.MaxTimeout = TimeSpan.FromMinutes(1);
					break;
				case "endless":
					options.MaxTimeout = TimeSpan.MaxValue;
					break;
				case "output":
					options.MaxOutputLength = 0;
					break;
				default:
					options.AllowedWorkingRoots.Add("relative");
					break;
			}
		});

	/// <summary>
	/// Windows hands a batch file to a shell, which reads the arguments as commands. It drops trailing dots and spaces from a
	/// file name, so those names are batch files too. A program is named by its absolute path.
	/// </summary>
	[Theory]
	[InlineData("tool.bat")]
	[InlineData("tool.CMD")]
	[InlineData("tool.cmd.")]
	[InlineData("tool.bat ")]
	[InlineData("tool.cmd . .")]
	public void AddScriptSteps_BatchFileCommand_FailsAtStart(string name)
		=> AssertFailsAtStart(options => options.Commands["batch"] = ScriptStepsHost.Command(Path.Join(Path.GetTempPath(), name)));

	[Theory]
	[InlineData("")]
	[InlineData("tool")]
	[InlineData("bin/tool")]
	public void AddScriptSteps_CommandWithoutAnAbsolutePath_FailsAtStart(string fileName)
		=> AssertFailsAtStart(options => options.Commands["relative"] = ScriptStepsHost.Command(fileName));

	/// <summary>The second pattern is valid only inside the group that anchors it, where it would accept every argument.</summary>
	[Theory]
	[InlineData("[a-z")]
	[InlineData("a)|(?:.*")]
	public void AddScriptSteps_UnusableArgumentPattern_FailsAtStart(string pattern)
		=> AssertFailsAtStart(options =>
		{
			ScriptCommandOptions command = ScriptStepsHost.Command(ScriptStepsHost.Shell);
			command.ArgumentPattern = pattern;
			options.Commands["pattern"] = command;
		});

	/// <summary>
	/// These variables make the loader or bash run code of a file they name, so a request that sets one runs what it likes.
	/// </summary>
	[Theory]
	[InlineData("LD_PRELOAD")]
	[InlineData("LD_LIBRARY_PATH")]
	[InlineData("LD_AUDIT")]
	[InlineData("DYLD_INSERT_LIBRARIES")]
	[InlineData("BASH_ENV")]
	public void AddScriptSteps_LoaderVariableAllowed_FailsAtStart(string variable)
		=> AssertFailsAtStart(options =>
		{
			ScriptCommandOptions command = ScriptStepsHost.Command(ScriptStepsHost.Shell);
			command.AllowedEnvironment.Add(variable);
			options.Commands["loader"] = command;
		});

	/// <summary>
	/// Other variables that decide what a program loads or runs have uses, so the host starts and says so in the log. An
	/// ordinary name draws no warning.
	/// </summary>
	[Theory]
	[InlineData("PATH", true)]
	[InlineData("NODE_OPTIONS", true)]
	[InlineData("PYTHONPATH", true)]
	[InlineData("DOTNET_STARTUP_HOOKS", true)]
	[InlineData("REPORT_REGION", false)]
	public void AddScriptSteps_VariableThatLoadsCodeAllowed_IsWarnedAbout(string variable, bool warned)
	{
		RecordingLogger logger = new();
		using ScriptStepsHost host = new(
			options => options.Commands["shell"].AllowedEnvironment.Add(variable),
			services => services.AddSingleton<ILogger<ScriptSteps>>(logger));

		if (warned)
		{
			string entry = Assert.Single(logger.Entries);
			Assert.Contains(variable, entry, StringComparison.Ordinal);
			Assert.Contains("'shell'", entry, StringComparison.Ordinal);
		}
		else
		{
			Assert.Empty(logger.Entries);
		}
	}

	private static void AssertFailsAtStart(Action<ScriptStepOptions> configure)
	{
		using ServiceProvider provider = Register(SERVICE_KEY, configure);

		Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	private static ServiceProvider Register(string? serviceKey, Action<ScriptStepOptions>? configure = null)
	{
		ServiceCollection services = [];
		if (configure is not null)
		{
			services.Configure(serviceKey, configure);
		}

		new RecordingStepWorkerBuilder(services).AddScriptSteps(serviceKey);
		return services.BuildServiceProvider();
	}
}
