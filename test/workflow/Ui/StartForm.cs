// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// What the tests of the start page share: the wait for the form and the button that starts a workflow.
/// </summary>
/// <remarks>
/// The form is shown only once the permission lookup and the read of the instance to copy are done, and they may still be running when the page is rendered, so a test waits for the form before it looks at it. The wait ends with the
/// form, not after a time, and the limit only decides when a form that never comes is reported.
/// </remarks>
internal static class StartForm
{
	/// <summary>How long a test waits for the form before it reports that the form never came.</summary>
	public static readonly TimeSpan FormTimeout = TimeSpan.FromSeconds(10);

	/// <summary>Waits until the form is shown.</summary>
	/// <param name="cut">The rendered page.</param>
	/// <returns>The page, for chaining.</returns>
	public static IRenderedComponent<StartWorkflowPage> WaitForTheForm(IRenderedComponent<StartWorkflowPage> cut)
	{
		ArgumentNullException.ThrowIfNull(cut);

		cut.WaitForAssertion(
			() => Assert.Single(cut.FindAll("[data-testid=wf-start-submit]")),
			FormTimeout);

		return cut;
	}

	/// <summary>Finds the button that starts the workflow.</summary>
	/// <param name="cut">The rendered page.</param>
	/// <returns>The button.</returns>
	public static IElement StartButton(IRenderedComponent<StartWorkflowPage> cut)
	{
		ArgumentNullException.ThrowIfNull(cut);

		return cut.Find("[data-testid=wf-start-submit]");
	}
}
