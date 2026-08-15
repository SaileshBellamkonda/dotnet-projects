// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// Configures which browser origins may call the API directly.
/// </summary>
/// <remarks>
/// Only a browser enforces CORS, so this matters to a client running in one on another origin than the API's own; a
/// server-side caller, or one that reaches the API through a same-origin proxy, needs none of it.
/// <para>
/// Settable properties, not <c>init</c> — see <see cref="WorkflowApiOptions"/>'s remarks on why the configuration
/// binder silently leaves an <c>init</c>-only property at its default instead of binding it.
/// </para>
/// </remarks>
public sealed class WorkflowApiCorsOptions
{
	/// <summary>Gets the origins a browser may call the API from, for example <c>https://ops.example.com</c>.</summary>
	/// <value>
	/// Empty by default, which leaves CORS unconfigured: the API adds no CORS service, middleware, policy or header, so
	/// a host's own CORS setup is unaffected.
	/// </value>
	/// <remarks>
	/// Each entry is an exact origin — scheme, host and any non-default port, with no path and no trailing slash. <c>*</c>
	/// is refused at startup, alone or among other entries: it would allow every origin. A
	/// listed origin may send the <c>Authorization</c> and <c>Content-Type</c> request headers and read the
	/// <c>X-Total-Count</c>, <c>Location</c> and <c>X-Next-Sequence</c> response headers; cookies and other browser
	/// credentials are never allowed. The policy covers the control and admin planes and the approval routes, never the
	/// store plane: that is a worker's surface, and no browser has any business calling it.
	/// </remarks>
	public IReadOnlyList<string> AllowedOrigins { get; set; } = [];
}
