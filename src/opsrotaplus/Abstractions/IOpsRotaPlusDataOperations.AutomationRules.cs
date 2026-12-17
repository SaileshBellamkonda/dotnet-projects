// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

public partial interface IOpsRotaPlusDataOperations
{
	#region AutomationRule

	/// <summary>
	/// Retrieves an automation rule entity by its unique identifier for robust automation management and cross-system operations.
	/// Enables precise automation rule lookup using system-assigned GUIDs.
	/// </summary>
	/// <param name="id">The automation rule’s unique <see cref="Guid"/> identifier for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="AutomationRule"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for an automation rule entity matching the provided unique identifier.
	/// If no automation rule is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var rule = await dataOps.GetAutomationRuleByIdAsync(ruleId);
	/// // rule will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<AutomationRule?> GetAutomationRuleByIdAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active automation rule entities for robust automation management and efficient querying.
	/// Enables bulk operations and cross-system lookups using system-assigned GUIDs.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active <see cref="AutomationRule"/> entities.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more rows are active than the store returns in one list; no partial list is returned.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all automation rule entities that are currently enabled and not marked as deleted.
	/// The returned rules can be used for further automation-specific operations or cross-system integrations.
	/// </remarks>
	/// <example>
	/// <code>
	/// var activeRules = await dataOps.GetActiveAutomationRulesAsync();
	/// // activeRules contains all enabled automation rule entities
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<AutomationRule>> GetActiveAutomationRulesAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active automation rule entities from cache for robust automation management and efficient querying.
	/// Enables high-performance bulk operations and cross-system lookups using system-assigned GUIDs.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active <see cref="AutomationRule"/> entities from cache.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more rows are active than the store returns in one list; no partial list is returned.</exception>
	/// <remarks>
	/// This method retrieves automation rule entities from a cache for improved performance.
	/// Only rules that are currently enabled and not marked as deleted are returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var cachedRules = await dataOps.GetActiveAutomationRulesCachedAsync();
	/// // cachedRules contains all enabled automation rule entities from cache
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<AutomationRule>> GetActiveAutomationRulesCachedAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a new automation rule entity in the system and returns the assigned unique identifier.
	/// Enables robust automation onboarding with strict validation of required fields.
	/// </summary>
	/// <param name="automationRule">The <see cref="AutomationRuleCreateRequest"/> containing automation rule details for creation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the unique <see cref="Guid"/> assigned to the newly created automation rule.
	/// </returns>
	/// <remarks>
	/// This method validates the <see cref="AutomationRuleCreateRequest"/> and persists the automation rule entity to the underlying data store.
	/// Upon successful creation, the system-assigned GUID is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newRuleId = await dataOps.CreateAutomationRuleAsync(newAutomationRuleRequest);
	/// // newRuleId will be the GUID of the created automation rule
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRuleCreateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<Guid> CreateAutomationRuleAsync(AutomationRuleCreateRequest automationRule, CancellationToken cancellationToken = default);

	/// <summary>
	/// Updates an existing automation rule entity in the system with new information.
	/// Enables robust automation rule management and ensures strict validation of updated fields.
	/// </summary>
	/// <param name="automationRule">The <see cref="AutomationRuleUpdateRequest"/> containing updated automation rule details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="automationRule"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// This method validates the <see cref="AutomationRuleUpdateRequest"/> and applies the changes to the underlying data store.
	/// Only the fields present in the update request are modified; other fields remain unchanged.
	/// Returns <c>true</c> if the automation rule was found and updated, or <c>false</c> if the automation rule does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.UpdateAutomationRuleAsync(updateRequest);
	/// // success will be true if the automation rule was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRuleUpdateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> UpdateAutomationRuleAsync(AutomationRuleUpdateRequest automationRule, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deactivates an automation rule entity in the system by its unique identifier.
	/// Enables robust automation rule lifecycle management by marking the rule as inactive without permanent deletion.
	/// </summary>
	/// <param name="id">The automation rule’s unique <see cref="Guid"/> identifier for deactivation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the automation rule entity in the underlying data store to mark it as inactive.
	/// Returns <c>true</c> if the automation rule was found and deactivated, or <c>false</c> if the rule does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeactivateAutomationRuleAsync(ruleId);
	/// // success will be true if the automation rule was deactivated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeactivateAutomationRuleAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes an automation rule entity from the system by its unique identifier.
	/// Enables robust automation rule lifecycle management by permanently removing the automation rule record.
	/// </summary>
	/// <param name="id">The automation rule’s unique <see cref="Guid"/> identifier for deletion.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for an automation rule entity matching the provided unique identifier and removes it permanently.
	/// Returns <c>true</c> if the automation rule was found and deleted, or <c>false</c> if the rule does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeleteAutomationRuleAsync(ruleId);
	/// // success will be true if the automation rule was deleted, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeleteAutomationRuleAsync(Guid id, CancellationToken cancellationToken = default);

	#endregion AutomationRule
}
