// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>Tests of <c>AddFileSteps</c>: keyed and unkeyed registration, the defaults and the validation when the host starts.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddFileSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		Assert.NotNull(provider.GetRequiredService<IFileSteps>());
		Assert.Null(provider.GetKeyedService<IFileSteps>(SERVICE_KEY));
	}

	[Fact]
	public void AddFileSteps_WithAServiceKey_RegistersAKeyedService()
	{
		using ServiceProvider provider = Register(SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<IFileSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<IFileSteps>());
	}

	[Fact]
	public void FileStepOptions_Defaults_AreTheDocumentedLimits()
	{
		FileStepOptions options = new();

		Assert.Empty(options.AllowedRoots);
		Assert.Empty(options.ReadOnlyRoots);
		Assert.Equal(65_536, options.MaxInlineBytes);
		Assert.Equal(1_073_741_824L, options.MaxFileBytes);
		Assert.Equal(1_000, options.MaxListEntries);
		Assert.Equal(10_000, options.MaxArchiveEntries);
		Assert.Equal(1_073_741_824L, options.MaxExtractedBytes);
	}

	[Theory]
	[InlineData("inline")]
	[InlineData("file")]
	[InlineData("list")]
	[InlineData("entries")]
	[InlineData("extracted")]
	[InlineData("allowed")]
	[InlineData("readonly")]
	public void AddFileSteps_UnusableOptions_FailAtStart(string broken)
	{
		using ServiceProvider provider = Register(SERVICE_KEY, options =>
		{
			switch (broken)
			{
				case "inline":
					options.MaxInlineBytes = 0;
					break;
				case "file":
					options.MaxFileBytes = 0;
					break;
				case "list":
					options.MaxListEntries = 0;
					break;
				case "entries":
					options.MaxArchiveEntries = 0;
					break;
				case "extracted":
					options.MaxExtractedBytes = 0;
					break;
				case "allowed":
					options.AllowedRoots.Add("relative");
					break;
				default:
					options.ReadOnlyRoots.Add("relative");
					break;
			}
		});

		Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	private static ServiceProvider Register(string? serviceKey, Action<FileStepOptions>? configure = null)
	{
		ServiceCollection services = [];
		if (configure is not null)
		{
			services.Configure(serviceKey, configure);
		}

		new RecordingStepWorkerBuilder(services).AddFileSteps(serviceKey);
		return services.BuildServiceProvider();
	}
}
