// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Terraform.Internal;

/// <content>Plan and apply.</content>
internal sealed partial class TerraformSteps
{
	// Everything of the request is checked before a secret is read or a program starts
	private async Task<TerraformPlanResultV1> PlanAsync(TerraformPlanRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		(TerraformWorkspaceOptions workspace, string directory) = FindWorkspace(request.Workspace);
		string plans = PlanDirectory();
		CheckVariables(request.Workspace, workspace, request.Variables);
		if (request.Destroy && !options.AllowDestroy)
		{
			throw Deny("A plan that removes everything needs AllowDestroy.");
		}

		Dictionary<string, string> secretValues = await ReadSecretsAsync(workspace, cancellationToken).ConfigureAwait(false);
		TerraformRedaction redaction = new(secretValues.Values);
		TerraformPlanStore.EnsurePrivate(plans);
		TerraformPlanStore.RemoveExpired(options, clock);

		string id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
		string name = TerraformPlanStore.PathOf(plans, id, optionsName, request.Workspace, directory, InstanceOf(context));
		string plan = name + ".tfplan";
		string variables = name + ".tfvars.json";
		bool saved = false;
		try
		{
			await InitAsync(directory, cancellationToken).ConfigureAwait(false);
			await WriteVariablesAsync(variables, request.Variables, secretValues, cancellationToken).ConfigureAwait(false);

			List<string> arguments = ["plan", "-input=false", "-no-color", "-detailed-exitcode", $"-var-file={variables}", $"-out={plan}"];
			if (request.Destroy)
			{
				arguments.Add("-destroy");
			}

			// With -detailed-exitcode: 0 for no changes, 2 for changes, 1 for an error
			int exitCode = await RunAsync("plan", arguments, directory, target: null, cancellationToken, 0, 2).ConfigureAwait(false);
			if (!File.Exists(plan))
			{
				throw Refuse("The program saved no plan.");
			}

			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(plan, UnixFileMode.UserRead | UnixFileMode.UserWrite);
			}

			IReadOnlyList<(string Address, IReadOnlyList<string> Actions)> changes = await ShowAsync(plan, directory, cancellationToken).ConfigureAwait(false);
			(List<TerraformResourceChangeV1> resources, bool truncated) = Describe(changes, redaction);
			byte[] hash = await HashAsync(plan, cancellationToken).ConfigureAwait(false);
			saved = true;
			return new TerraformPlanResultV1(
				exitCode == 2,
				changes.Count(static change => change.Actions.Contains("create")),
				changes.Count(static change => change.Actions.Contains("update")),
				changes.Count(static change => change.Actions.Contains("delete")),
				resources,
				id,
				Convert.ToHexStringLower(hash),
				truncated);
		}
		finally
		{
			TerraformPlanStore.Delete(variables);
			if (!saved)
			{
				TerraformPlanStore.Delete(plan);
			}
		}
	}

	private async Task<TerraformApplyResultV1> ApplyAsync(TerraformApplyRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		if (!options.AllowApply)
		{
			throw Deny("Applying needs AllowApply.");
		}

		(TerraformWorkspaceOptions workspace, string directory) = FindWorkspace(request.Workspace);
		string plans = PlanDirectory();
		if (request.PlanId is null || !PlanIdPattern().IsMatch(request.PlanId))
		{
			throw Deny("PlanId is not the identifier of a plan.");
		}

		if (request.PlanSha256 is null || !HashPattern().IsMatch(request.PlanSha256))
		{
			throw Deny("PlanSha256 is not a SHA-256 in hexadecimal.");
		}

		TerraformRedaction redaction = new((await ReadSecretsAsync(workspace, cancellationToken).ConfigureAwait(false)).Values);
		TerraformPlanStore.EnsurePrivate(plans);
		string plan = TerraformPlanStore.PathOf(plans, request.PlanId, optionsName, request.Workspace, directory, InstanceOf(context)) + ".tfplan";
		(string claimed, DateTime saved) = Claim(plan);
		bool started = false;
		try
		{
			byte[] hash = await HashAsync(claimed, cancellationToken).ConfigureAwait(false);
			if (!CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(request.PlanSha256)))
			{
				throw Deny("The hash of the saved plan is not the one that was passed.");
			}

			await InitAsync(directory, cancellationToken).ConfigureAwait(false);
			if (!options.AllowDestroy)
			{
				// Judged from the file that is applied, whatever the arguments of the plan were
				IReadOnlyList<(string Address, IReadOnlyList<string> Actions)> changes = await ShowAsync(claimed, directory, cancellationToken).ConfigureAwait(false);
				if (changes.Any(static change => change.Actions.Any(TerraformPlanReader.CanRemove)))
				{
					throw Deny("The plan removes resources, which needs AllowDestroy.");
				}
			}

			MemoryStream written = new();
			await using (written.ConfigureAwait(false))
			{
				started = true;
				try
				{
					_ = await RunAsync("apply", ["apply", "-input=false", "-no-color", claimed], directory, written, cancellationToken, 0).ConfigureAwait(false);
				}
				catch (ProgramNotStartedException)
				{
					started = false;
					throw;
				}
				catch (OperationCanceledException) when (logger is not null)
				{
					// The cancellation hides how the program ended
					LogCancelledApply(logger, request.Workspace);
					throw;
				}

				(string output, bool cut) = redaction.ApplyAndCut(
					Encoding.UTF8.GetString(written.GetBuffer(), 0, (int)written.Length), written.Length >= MAX_TEXT_BYTES, options.MaxOutputLength);
				return new TerraformApplyResultV1(output.TrimEnd('\r', '\n'), cut);
			}
		}
		finally
		{
			// A plan that an apply started with is gone, whatever came of it; one that was refused stays for the right call
			if (started)
			{
				TerraformPlanStore.Delete(claimed);
			}
			else
			{
				Release(claimed, plan, saved);
			}
		}
	}

	// A plan belongs to the workflow instance, not to one execution of it; a step run without the engine has none
	private static string InstanceOf(StepRunContext? context) => context?.Instance.InstanceId ?? string.Empty;

	// Renaming takes the plan for this call, so that two applies cannot both run it
	private (string Path, DateTime Saved) Claim(string plan)
	{
		FileInfo file = new(plan);
		if (!file.Exists)
		{
			throw Refuse("There is no saved plan of this identifier for this workspace and workflow instance. It may have been applied or removed, or saved by another worker.");
		}

		if (file.LastWriteTimeUtc < clock.GetUtcNow().UtcDateTime - options.PlanRetention)
		{
			TerraformPlanStore.Delete(plan);
			throw Deny("The saved plan is older than PlanRetention and was removed. Plan again.");
		}

		DateTime saved = file.LastWriteTimeUtc;
		string claimed = plan + TerraformPlanStore.CLAIMED;
		try
		{
			File.Move(plan, claimed);
		}
		catch (IOException)
		{
			throw Refuse("The saved plan is being applied.");
		}

		// The retention runs from now, so that no cleanup takes the file while it is used
		File.SetLastWriteTimeUtc(claimed, clock.GetUtcNow().UtcDateTime);
		return (claimed, saved);
	}

	private static void Release(string claimed, string plan, DateTime saved)
	{
		try
		{
			// A refused call must not make the plan younger
			File.SetLastWriteTimeUtc(claimed, saved);
			File.Move(claimed, plan);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The plan cannot be applied any more, which is the safe side
		}
	}

	private static async Task<byte[]> HashAsync(string path, CancellationToken cancellationToken)
	{
		FileStream file = File.OpenRead(path);
		await using (file.ConfigureAwait(false))
		{
			return await SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false);
		}
	}

	private static void CheckVariables(string name, TerraformWorkspaceOptions workspace, IReadOnlyDictionary<string, JsonElement>? variables)
	{
		foreach (string variable in variables?.Keys ?? [])
		{
			// The name of the request is not quoted: it could hold a value
			if (!WorkflowStepsTerraformWorkerBuilderExtensions.VariableName().IsMatch(variable))
			{
				throw Deny("A variable name of the request is not an identifier.");
			}

			if (workspace.SecretVariables.ContainsKey(variable))
			{
				throw Deny($"A variable of the workspace '{name}' is secret and set by the host, so a request cannot pass it.");
			}
		}
	}

	private static async Task WriteVariablesAsync(
		string path, IReadOnlyDictionary<string, JsonElement>? variables, Dictionary<string, string> secretValues, CancellationToken cancellationToken)
	{
		FileStreamOptions settings = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write };
		if (!OperatingSystem.IsWindows())
		{
			settings.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		}

		FileStream file = new(path, settings);
		await using (file.ConfigureAwait(false))
		{
			Utf8JsonWriter writer = new(file);
			await using (writer.ConfigureAwait(false))
			{
				writer.WriteStartObject();
				foreach ((string name, JsonElement value) in variables ?? new Dictionary<string, JsonElement>())
				{
					writer.WritePropertyName(name);
					if (value.ValueKind == JsonValueKind.Undefined)
					{
						writer.WriteNullValue();
					}
					else
					{
						value.WriteTo(writer);
					}
				}

				foreach ((string name, string value) in secretValues)
				{
					writer.WriteString(name, value);
				}

				writer.WriteEndObject();
				await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private (List<TerraformResourceChangeV1> Resources, bool Truncated) Describe(
		IReadOnlyList<(string Address, IReadOnlyList<string> Actions)> changes, TerraformRedaction redaction)
	{
		List<TerraformResourceChangeV1> resources = [];
		long length = 0;
		foreach ((string address, IReadOnlyList<string> actions) in changes)
		{
			if (actions is ["no-op"] or ["read"])
			{
				continue;
			}

			TerraformResourceChangeV1 resource = new(redaction.Apply(address), string.Join(',', actions));
			length += resource.Address.Length + resource.Action.Length;
			if (length > options.MaxOutputLength)
			{
				return (resources, true);
			}

			resources.Add(resource);
		}

		return (resources, false);
	}
}
