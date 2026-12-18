// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The registrations that the verbs of the engine made in a service collection, kept in the collection itself, so that the verb that removes the engine takes out exactly those and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// A registration cannot always be found by its type (the validation of the options at the start of the host is registered as a factory, which no type identifies), and a removal by service type would take out registrations that other packages made. The set
/// is therefore recorded when the registrations are made: <see cref="PolicyEngineBuilderExtensions.AddPolicyEngine"/> and <see cref="PolicyEngineBuilderExtensions.UpdatePolicyEngine"/> record the descriptors they made, and
/// <see cref="PolicyEngineBuilderExtensions.RemovePolicyEngine"/> removes those descriptors, by reference, and then this object. The presence of this object in the collection is also how a second addition of the engine knows that it has been made.
/// </para>
/// </remarks>
internal sealed class EngineRegistrations : FeatureRegistrations;
