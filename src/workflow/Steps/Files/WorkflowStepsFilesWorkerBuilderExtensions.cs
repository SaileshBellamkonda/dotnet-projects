// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Files.Internal;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>Extension methods that register the Files steps in Workflow.</summary>
public static class WorkflowStepsFilesWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IFileSteps"/> and its steps with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="FileStepOptions"/> and prefixes the step names; <see langword="null"/> or blank for the
	/// unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts and a limit is not positive or a root is not an absolute path.</exception>
	public static IWorkflowWorkerBuilder AddFileSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<FileStepOptions>(optionsName)
			.Validate(static options => options.MaxInlineBytes > 0, "FileStepOptions.MaxInlineBytes must be greater than zero.")
			.Validate(static options => options.MaxFileBytes > 0, "FileStepOptions.MaxFileBytes must be greater than zero.")
			.Validate(static options => options.MaxListEntries > 0, "FileStepOptions.MaxListEntries must be greater than zero.")
			.Validate(static options => options.MaxArchiveEntries > 0, "FileStepOptions.MaxArchiveEntries must be greater than zero.")
			.Validate(static options => options.MaxExtractedBytes > 0, "FileStepOptions.MaxExtractedBytes must be greater than zero.")
			.Validate(static options => options.AllowedRoots.All(static root => Path.IsPathFullyQualified(root)), "FileStepOptions.AllowedRoots must hold absolute paths.")
			.Validate(static options => options.ReadOnlyRoots.All(static root => Path.IsPathFullyQualified(root)), "FileStepOptions.ReadOnlyRoots must hold absolute paths.")
			.ValidateOnStart();

		builder.Services.TryAddKeyedTransient<IFileSteps>(key, static (_, _) => new FileSteps());

		return builder.AddAnnotatedStepsFromInterface<IFileSteps>(serviceKey);
	}
}
