// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Ui.Services;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Pages;

/// <summary>Lists, adds, changes and removes automation rules, for administrators.</summary>
public sealed partial class AutomationRulePage
{
	private IReadOnlyList<AutomationRuleResponse>? _rules;

	private bool _forbidden;

	private bool _failed;

	private HttpStatusCode? _status;

	private Guid? _editing;

	private string? _description;

	private string? _order = "0";

	private string _tool = "Workflow";

	private string? _conditions;

	private string? _config;

	private bool _active = true;

	/// <inheritdoc/>
	protected override async Task OnInitializedAsync()
	{
		_forbidden = !await MayAsync(OpsRotaPlusApiPolicyNames.ADMIN).ConfigureAwait(true);

		if (!_forbidden)
		{
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private async Task LoadAsync()
	{
		_failed = false;
		(IReadOnlyList<AutomationRuleResponse>? rules, HttpStatusCode? status) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListAutomationRulesAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);

		if (rules is null)
		{
			(_failed, _status) = (true, status);
			return;
		}

		_rules = [.. rules.OrderBy(static rule => rule.Order)];
	}

	private void Edit(AutomationRuleResponse rule)
	{
		_editing = rule.Id;
		_description = rule.Description;
		_order = rule.Order.ToString(CultureInfo.InvariantCulture);
		_tool = rule.Tool;
		_conditions = rule.Conditions.ToJsonString();
		_config = rule.ToolConfig.ToJsonString();
		_active = rule.IsActive;
		Notice = null;
	}

	private void Clear() => (_editing, _description, _order, _tool, _conditions, _config, _active) = (null, null, "0", "Workflow", null, null, true);

	private async Task SaveAsync()
	{
		if (!int.TryParse(_order, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int order))
		{
			Notice = "The order is a whole number.";
			return;
		}

		if (!JsonText.TryReadObject(_conditions, out JsonObject? conditions))
		{
			Notice = "The condition must be a JSON object.";
			return;
		}

		if (!JsonText.TryReadObject(_config, out JsonObject? config))
		{
			Notice = "The settings of the tool must be a JSON object.";
			return;
		}

		string? description = string.IsNullOrWhiteSpace(_description) ? null : _description.Trim();
		bool saved = _editing is { } id
			? await ChangeAsync(
				() => Client.UpdateAutomationRuleAsync(
					id,
					new UpdateAutomationRuleRequest
					{
						Description = description,
						ClearDescription = description is null,
						Order = order,
						Conditions = conditions,
						Tool = _tool,
						ToolConfig = config,
						IsActive = _active
					},
					Lifetime),
				"The rule is changed.").ConfigureAwait(true)
			: await ChangeAsync(
				async () => await Client.CreateAutomationRuleAsync(
					new CreateAutomationRuleRequest
					{
						Description = description,
						Order = order,
						Conditions = conditions,
						Tool = _tool,
						ToolConfig = config,
						IsActive = _active
					},
					Lifetime).ConfigureAwait(false),
				"The rule is added.").ConfigureAwait(true);

		if (saved)
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private async Task RemoveAsync(Guid id)
	{
		if (await ChangeAsync(() => Client.DeleteAutomationRuleAsync(id, Lifetime), "The rule is removed.").ConfigureAwait(true))
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}
}
