// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>One report of an <see cref="IChangeListener"/> to the change feed.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Payload">The text of the notification for <see cref="ChangeListenerEventKind.Notification"/>, otherwise <see langword="null"/>.</param>
internal readonly record struct ChangeListenerEvent(ChangeListenerEventKind Kind, string? Payload = null);
