// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>Tests of <c>AddTransformSteps</c>: keyed and unkeyed registration, the defaults and the validation when the host starts.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransformStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddTransformSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		Assert.NotNull(provider.GetRequiredService<ITransformSteps>());
		Assert.Null(provider.GetKeyedService<ITransformSteps>(SERVICE_KEY));
	}

	[Fact]
	public void AddTransformSteps_WithAServiceKey_RegistersAKeyedService()
	{
		using ServiceProvider provider = Register(SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<ITransformSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<ITransformSteps>());
	}

	[Fact]
	public void TransformStepOptions_Defaults_AreTheDocumentedLimits()
	{
		TransformStepOptions options = new();

		Assert.Empty(options.AllowedRoots);
		Assert.Equal(1_048_576, options.MaxInputBytes);
		Assert.Equal(262_144, options.MaxOutputBytes);
	}

	[Theory]
	[InlineData(0, 1, null)]
	[InlineData(1, 0, null)]
	[InlineData(1, 1, "relative")]
	[InlineData(1, 1, "")]
	public void AddTransformSteps_UnusableOptions_FailAtStart(int maxInputBytes, int maxOutputBytes, string? root)
	{
		using ServiceProvider provider = Register(SERVICE_KEY, options =>
		{
			options.MaxInputBytes = maxInputBytes;
			options.MaxOutputBytes = maxOutputBytes;
			if (root is not null)
			{
				options.AllowedRoots.Add(root);
			}
		});

		Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	private static ServiceProvider Register(string? serviceKey, Action<TransformStepOptions>? configure = null)
	{
		ServiceCollection services = [];
		if (configure is not null)
		{
			services.Configure(serviceKey, configure);
		}

		new RecordingStepWorkerBuilder(services).AddTransformSteps(serviceKey);
		return services.BuildServiceProvider();
	}
}
