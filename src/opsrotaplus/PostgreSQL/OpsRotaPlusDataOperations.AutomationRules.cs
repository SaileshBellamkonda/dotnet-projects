// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
	#region AutomationRule

	/// <summary>
	/// Maps an <see cref="AutomationTool"/> to the label <c>opsrotaplus.automation_rules.tool</c> stores.
	/// </summary>
	/// <remarks>
	/// Not <see cref="Enum.ToString()"/>: the labels are lowercase (<c>'workflow'</c>, <c>'ansible'</c>) and a check
	/// constraint rejects any other spelling.
	/// </remarks>
	private static string ToPostgresLabel(AutomationTool tool) => tool switch
	{
		AutomationTool.Workflow => "workflow",
		AutomationTool.Ansible => "ansible",
		_ => throw new ArgumentOutOfRangeException(nameof(tool), tool, "Unrecognized automation tool."),
	};

	/// <summary>Maps a label read from <c>opsrotaplus.automation_rules.tool</c> back to its <see cref="AutomationTool"/> member.</summary>
	/// <param name="label">The stored label.</param>
	/// <returns>The <see cref="AutomationTool"/> member the label names.</returns>
	/// <exception cref="InvalidDataException">Thrown when <paramref name="label"/> names no member.</exception>
	private static AutomationTool ParseAutomationTool(string label) => label switch
	{
		"workflow" => AutomationTool.Workflow,
		"ansible" => AutomationTool.Ansible,
		_ => throw new InvalidDataException($"Column opsrotaplus.automation_rules.tool holds the unrecognized label '{label}'."),
	};

	/// <summary>
	/// Retrieves an <see cref="AutomationRule"/> entity from the database by its unique identifier.
	/// Enables lookup of automation rule details using a system-assigned GUID.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the automation rule.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{AutomationRule}"/> representing the asynchronous operation that returns the <see cref="AutomationRule"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>automation_rules</c> table to retrieve the automation rule entity by its unique identifier.
	/// The unique identifier is typically a GUID assigned to the automation rule in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var rule = await dataOps.GetAutomationRuleByIdAsync(ruleId);
	/// // rule will contain the automation rule entity if found, or null otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<AutomationRule?> GetAutomationRuleByIdAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Automation rule ID cannot be empty.", nameof(id));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				DESCRIPTION,
				SORT_ORDER,
				CONDITIONS,
				TOOL,
				TOOL_CONFIG,
				IS_ACTIVE,
				METADATA,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.AUTOMATION_RULES
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			MapAutomationRuleAsync,
			$"Failed to get automation rule by id: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="AutomationRule"/> entities from the database.
	/// Enables enumeration of enabled, non-deleted automation rules for workflow automation.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;AutomationRule&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active automation rules.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more than <see cref="MaxActiveRows"/> rows are active; no partial list is returned.</exception>
	/// <remarks>
	/// This method queries the <c>automation_rules</c> table for all records with <c>is_active = TRUE</c>.
	/// Active automation rules are those currently enabled and not marked as deleted in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var rules = await dataOps.GetActiveAutomationRulesAsync();
	/// // rules will contain all active automation rules
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<AutomationRule>> GetActiveAutomationRulesAsync(CancellationToken cancellationToken = default)
	{
		return await QueryActiveListAsync(
			"""
			SELECT
				ID,
				DESCRIPTION,
				SORT_ORDER,
				CONDITIONS,
				TOOL,
				TOOL_CONFIG,
				IS_ACTIVE,
				METADATA,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.AUTOMATION_RULES
			WHERE
				IS_ACTIVE = TRUE
			ORDER BY
				SORT_ORDER ASC, ID
			LIMIT
				@LIMIT
			""",
			MapAutomationRuleAsync,
			"Failed to get active automation rules",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="AutomationRule"/> entities from cache for improved performance.
	/// Enables fast enumeration of enabled, non-deleted automation rules for workflow automation.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;AutomationRule&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active automation rules from cache.
	/// </returns>
	/// <remarks>
	/// This method checks the in-memory cache for active automation rules. If not present, it loads them from the database and populates the cache.
	/// The cache is per instance and holds a list for 30 minutes (measured on a UTC clock), so another node or process that changes
	/// the rules is not seen by this instance until its cached list expires. A load that was already running when one of the
	/// mutators below invalidated the cache does not store its result.
	/// Active automation rules are those currently enabled and not marked as deleted in the system.
	/// The cached list is invalidated by <see cref="CreateAutomationRuleAsync"/>, <see cref="UpdateAutomationRuleAsync"/>,
	/// <see cref="DeactivateAutomationRuleAsync"/>, and <see cref="DeleteAutomationRuleAsync"/>, so the very next
	/// call after any of those re-fetches from the database instead of serving a stale, pre-mutation list.
	/// </remarks>
	/// <example>
	/// <code>
	/// var rules = await dataOps.GetActiveAutomationRulesCachedAsync();
	/// // rules will contain all active automation rules from cache
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<AutomationRule>> GetActiveAutomationRulesCachedAsync(CancellationToken cancellationToken = default)
	{
		return await _cache.GetOrLoadAsync(GetActiveAutomationRulesAsync, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Creates a new <see cref="AutomationRule"/> entity in the system.
	/// Enables registration of automation rules for workflow automation and incident response.
	/// </summary>
	/// <param name="automationRule">The <see cref="AutomationRuleCreateRequest"/> entity containing automation rule details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Guid}"/> representing the asynchronous operation that returns the unique identifier (GUID) of the newly created automation rule.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="automationRule"/> is null.</exception>
	/// <exception cref="DataException">Thrown when the insertion fails to return a new automation rule ID.</exception>
	/// <remarks>
	/// The automation rule entity must have all required fields populated before calling this method.
	/// This method inserts a new record into the <c>automation_rules</c> table using the provided details.
	/// The method returns the GUID assigned to the automation rule upon successful creation.
	/// On success, invalidates <see cref="GetActiveAutomationRulesCachedAsync"/>'s cached list.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newId = await dataOps.CreateAutomationRuleAsync(new AutomationRuleCreateRequest { ... });
	/// // newId will be the GUID of the newly created automation rule
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{Guid}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-insert.html">PostgreSQL INSERT Documentation</seealso>
	public async Task<Guid> CreateAutomationRuleAsync(AutomationRuleCreateRequest automationRule, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(automationRule);

		return await InsertAsync(
			"""
			INSERT INTO
				OPSROTAPLUS.AUTOMATION_RULES (DESCRIPTION, SORT_ORDER, CONDITIONS, TOOL, TOOL_CONFIG, IS_ACTIVE, METADATA)
			VALUES
				(@DESCRIPTION, @SORT_ORDER, @CONDITIONS, @TOOL, @TOOL_CONFIG, @IS_ACTIVE, @METADATA)
			RETURNING
				ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@DESCRIPTION", automationRule.Description ?? (object)DBNull.Value);
				parameters.AddWithValue("@SORT_ORDER", automationRule.Order);
				parameters.AddWithValue("@CONDITIONS", NpgsqlDbType.Jsonb, automationRule.Conditions);
				parameters.AddWithValue("@TOOL", NpgsqlDbType.Text, ToPostgresLabel(automationRule.Tool));
				parameters.AddWithValue("@TOOL_CONFIG", NpgsqlDbType.Jsonb, automationRule.ToolConfig);
				parameters.AddWithValue("@IS_ACTIVE", automationRule.IsActive);
				parameters.AddWithValue("@METADATA", NpgsqlDbType.Jsonb, automationRule.Metadata);
			},
			"Failed to retrieve the new automation rule ID after insertion.",
			"Failed to create automation rule",
			cancellationToken,
			onInserted: _cache.Invalidate).ConfigureAwait(false);
	}

	/// <summary>
	/// Updates an existing <see cref="AutomationRule"/> entity in the system.
	/// Enables modification of automation rule details by unique identifier.
	/// </summary>
	/// <param name="automationRule">The <see cref="AutomationRuleUpdateRequest"/> entity with updated information.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="automationRule"/> is null.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="automationRule"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// The automation rule entity must have a valid unique identifier (GUID) to identify which automation rule to update.
	/// Only the fields that need to be updated should be modified in the automation rule entity.
	/// The method returns <c>true</c> if the update was successful, or <c>false</c> if the automation rule was not found.
	/// Either way, invalidates <see cref="GetActiveAutomationRulesCachedAsync"/>'s cached list.
	/// A property that is <see langword="null"/> keeps the stored value; a clear flag of the request sets its field to no value.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool updated = await dataOps.UpdateAutomationRuleAsync(new AutomationRuleUpdateRequest { ... });
	/// // updated will be true if the automation rule was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-update.html">PostgreSQL UPDATE Documentation</seealso>
	public async Task<bool> UpdateAutomationRuleAsync(AutomationRuleUpdateRequest automationRule, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(automationRule);
		ThrowIfSetAndCleared(automationRule.Description is not null, automationRule.ClearDescription, nameof(automationRule.Description), nameof(automationRule));

		// Update command to modify automation rule details based on automation rule ID and only update provided fields, ignoring nulls
		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.AUTOMATION_RULES
			SET
				DESCRIPTION = CASE WHEN @CLEAR_DESCRIPTION THEN NULL ELSE COALESCE(@DESCRIPTION, DESCRIPTION) END,
				SORT_ORDER = COALESCE(@SORT_ORDER, SORT_ORDER),
				CONDITIONS = COALESCE(@CONDITIONS, CONDITIONS),
				TOOL = COALESCE(@TOOL, TOOL),
				TOOL_CONFIG = COALESCE(@TOOL_CONFIG, TOOL_CONFIG),
				IS_ACTIVE = COALESCE(@IS_ACTIVE, IS_ACTIVE),
				METADATA = COALESCE(@METADATA, METADATA)
			WHERE
				ID = @ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@ID", automationRule.Id);
				parameters.AddWithValue("@CLEAR_DESCRIPTION", automationRule.ClearDescription);
				parameters.AddWithValue("@DESCRIPTION", automationRule.Description ?? (object)DBNull.Value);
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@SORT_ORDER", automationRule.Order.HasValue ? automationRule.Order.Value : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@CONDITIONS", automationRule.Conditions ?? (object)DBNull.Value);
				parameters.AddWithValue("@TOOL", NpgsqlDbType.Text, automationRule.Tool.HasValue ? ToPostgresLabel(automationRule.Tool.Value) : DBNull.Value);
				parameters.AddWithValue("@TOOL_CONFIG", automationRule.ToolConfig ?? (object)DBNull.Value);
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@IS_ACTIVE", automationRule.IsActive.HasValue ? automationRule.IsActive.Value : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@METADATA", automationRule.Metadata ?? (object)DBNull.Value);
			},
			$"Failed to update automation rule: {automationRule.Id}",
			cancellationToken,
			onExecuted: _cache.Invalidate).ConfigureAwait(false);
	}

	/// <summary>
	/// Deactivates an automation rule in the system by its unique identifier.
	/// Marks the automation rule as inactive without deleting the record.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the automation rule to deactivate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the <c>automation_rules</c> table, setting <c>is_active</c> to <c>FALSE</c> for the specified automation rule.
	/// The method returns <c>true</c> if the deactivation was successful, or <c>false</c> if the automation rule was not found.
	/// Either way, invalidates <see cref="GetActiveAutomationRulesCachedAsync"/>'s cached list.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deactivated = await dataOps.DeactivateAutomationRuleAsync(ruleId);
	/// // deactivated will be true if the automation rule was deactivated, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-update.html">PostgreSQL UPDATE Documentation</seealso>
	public async Task<bool> DeactivateAutomationRuleAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Automation rule ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.AUTOMATION_RULES
			SET
				IS_ACTIVE = FALSE
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to deactivate automation rule: {id}",
			cancellationToken,
			onExecuted: _cache.Invalidate).ConfigureAwait(false);
	}

	/// <summary>
	/// Deletes an <see cref="AutomationRule"/> entity from the system by its unique identifier.
	/// Removes the automation rule record from the database.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the automation rule to delete.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method deletes the record from the <c>automation_rules</c> table for the specified unique identifier.
	/// The method returns <c>true</c> if the deletion was successful, or <c>false</c> if the automation rule was not found.
	/// Either way, invalidates <see cref="GetActiveAutomationRulesCachedAsync"/>'s cached list.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deleted = await dataOps.DeleteAutomationRuleAsync(ruleId);
	/// // deleted will be true if the automation rule was deleted, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-delete.html">PostgreSQL DELETE Documentation</seealso>
	public async Task<bool> DeleteAutomationRuleAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Automation rule ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			DELETE
			FROM
				OPSROTAPLUS.AUTOMATION_RULES
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to delete automation rule: {id}",
			cancellationToken,
			onExecuted: _cache.Invalidate).ConfigureAwait(false);
	}

	#endregion AutomationRule
}
