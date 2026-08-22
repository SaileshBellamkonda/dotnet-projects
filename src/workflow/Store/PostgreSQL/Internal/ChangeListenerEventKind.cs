// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>What an <see cref="IChangeListener"/> reports to the change feed.</summary>
internal enum ChangeListenerEventKind
{
	/// <summary>The listener is connected and the database will now deliver every notification of the channel.</summary>
	Connected,

	/// <summary>A notification arrived.</summary>
	Notification,

	/// <summary>The listener lost its connection: notifications may be missed until it connects again.</summary>
	Lost,
}
