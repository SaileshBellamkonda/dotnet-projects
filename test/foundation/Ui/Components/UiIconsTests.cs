// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Lumeo.Icons;

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers <see cref="UiIcons"/>: every key names a glyph, the one meant for it, and nothing else does.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UiIconsTests : KitTestContext
{
	private const string SVG = "<svg viewBox=\"0 0 24 24\"><path d=\"M0 0h24v24H0z\"/></svg>";

	/// <summary>Gets every key, its value and the glyph it stands for.</summary>
	public static TheoryData<string, string, IconSource> Glyphs => new()
	{
		{ UiIcons.ACCOUNT, "Account", MaterialSymbolsFilled.AccountCircle },
		{ UiIcons.ACTIVE, "Active", MaterialSymbolsFilled.PlayCircle },
		{ UiIcons.API_KEYS, "ApiKeys", MaterialSymbolsFilled.Key },
		{ UiIcons.APPROVAL_APPROVED, "ApprovalApproved", MaterialSymbolsFilled.ThumbUp },
		{ UiIcons.APPROVAL_CANCELLED, "ApprovalCancelled", MaterialSymbolsFilled.DoNotDisturbOn },
		{ UiIcons.APPROVAL_DENIED, "ApprovalDenied", MaterialSymbolsFilled.ThumbDown },
		{ UiIcons.APPROVAL_PENDING, "ApprovalPending", MaterialSymbolsFilled.HourglassEmpty },
		{ UiIcons.APPROVAL_TIMED_OUT, "ApprovalTimedOut", MaterialSymbolsFilled.TimerOff },
		{ UiIcons.APPROVALS, "Approvals", MaterialSymbolsFilled.HowToReg },
		{ UiIcons.CHECK, "Check", MaterialSymbolsFilled.Check },
		{ UiIcons.CLEAN_UP, "CleanUp", MaterialSymbolsFilled.CleaningServices },
		{ UiIcons.CLONE, "Clone", MaterialSymbols.ContentCopy },
		{ UiIcons.CLOSE, "Close", MaterialSymbolsFilled.Close },
		{ UiIcons.COLLAPSE, "Collapse", MaterialSymbolsFilled.KeyboardArrowDown },
		{ UiIcons.COLLAPSE_ALL, "CollapseAll", MaterialSymbolsFilled.UnfoldLess },
		{ UiIcons.CONCEAL, "Conceal", MaterialSymbolsFilled.VisibilityOff },
		{ UiIcons.COPY, "Copy", MaterialSymbols.ContentCopy },
		{ UiIcons.DARK_MODE, "DarkMode", MaterialSymbolsFilled.DarkMode },
		{ UiIcons.DASHBOARD, "Dashboard", MaterialSymbolsFilled.Dashboard },
		{ UiIcons.DELETE, "Delete", MaterialSymbolsFilled.Delete },
		{ UiIcons.EMPTY, "Empty", MaterialSymbolsFilled.Inbox },
		{ UiIcons.ENTITIES, "Entities", MaterialSymbolsFilled.DataObject },
		{ UiIcons.EXPAND, "Expand", MaterialSymbolsFilled.ChevronRight },
		{ UiIcons.EXPAND_ALL, "ExpandAll", MaterialSymbolsFilled.UnfoldMore },
		{ UiIcons.EXPORT_GRAPH, "ExportGraph", MaterialSymbolsFilled.Image },
		{ UiIcons.EXPORT_HISTORY, "ExportHistory", MaterialSymbolsFilled.DataObject },
		{ UiIcons.FAILURE, "Failure", MaterialSymbolsFilled.Cancel },
		{ UiIcons.FEATURE_OFF, "FeatureOff", MaterialSymbolsFilled.ExtensionOff },
		{ UiIcons.FILTER, "Filter", MaterialSymbolsFilled.FilterList },
		{ UiIcons.FORBIDDEN, "Forbidden", MaterialSymbolsFilled.Lock },
		{ UiIcons.INFO, "Info", MaterialSymbolsFilled.Info },
		{ UiIcons.INSTANCES, "Instances", MaterialSymbolsFilled.AccountTree },
		{ UiIcons.LIGHT_MODE, "LightMode", MaterialSymbolsFilled.LightMode },
		{ UiIcons.LIVE_CONNECTING, "LiveConnecting", MaterialSymbolsFilled.Sync },
		{ UiIcons.LIVE_OFF, "LiveOff", MaterialSymbols.Block },
		{ UiIcons.LIVE_ON, "LiveOn", MaterialSymbolsFilled.Sensors },
		{ UiIcons.LIVE_POLLING, "LivePolling", MaterialSymbols.Schedule },
		{ UiIcons.LOCKED, "Locked", MaterialSymbolsFilled.Lock },
		{ UiIcons.MAINTENANCE, "Maintenance", MaterialSymbolsFilled.Build },
		{ UiIcons.MENU, "Menu", MaterialSymbolsFilled.Menu },
		{ UiIcons.NEUTRAL, "Neutral", MaterialSymbolsFilled.Circle },
		{ UiIcons.NODE_APPROVAL, "NodeApproval", MaterialSymbolsFilled.HowToReg },
		{ UiIcons.NODE_APPROVED, "NodeApproved", MaterialSymbolsFilled.ThumbUp },
		{ UiIcons.NODE_CANCELED, "NodeCanceled", MaterialSymbolsFilled.DoNotDisturbOn },
		{ UiIcons.NODE_COMPLETED, "NodeCompleted", MaterialSymbolsFilled.CheckCircle },
		{ UiIcons.NODE_CONTINUED_AS_NEW, "NodeContinuedAsNew", MaterialSymbolsFilled.Redo },
		{ UiIcons.NODE_DENIED, "NodeDenied", MaterialSymbolsFilled.ThumbDown },
		{ UiIcons.NODE_END, "NodeEnd", MaterialSymbolsFilled.Flag },
		{ UiIcons.NODE_ENTITY_CALL, "NodeEntityCall", MaterialSymbolsFilled.Storage },
		{ UiIcons.NODE_ENTITY_LOCK, "NodeEntityLock", MaterialSymbolsFilled.Lock },
		{ UiIcons.NODE_EVENT_WAIT, "NodeEventWait", MaterialSymbolsFilled.Notifications },
		{ UiIcons.NODE_FAILED, "NodeFailed", MaterialSymbolsFilled.Cancel },
		{ UiIcons.NODE_HELD, "NodeHeld", MaterialSymbolsFilled.Lock },
		{ UiIcons.NODE_PENDING, "NodePending", MaterialSymbolsFilled.RadioButtonUnchecked },
		{ UiIcons.NODE_QUEUED, "NodeQueued", MaterialSymbolsFilled.LibraryAdd },
		{ UiIcons.NODE_RUNNING, "NodeRunning", MaterialSymbolsFilled.Autorenew },
		{ UiIcons.NODE_SCHEDULED, "NodeScheduled", MaterialSymbols.Schedule },
		{ UiIcons.NODE_START, "NodeStart", MaterialSymbolsFilled.PlayArrow },
		{ UiIcons.NODE_STEP, "NodeStep", MaterialSymbolsFilled.Bolt },
		{ UiIcons.NODE_SUB_WORKFLOW, "NodeSubWorkflow", MaterialSymbolsFilled.AccountTree },
		{ UiIcons.NODE_TERMINATED, "NodeTerminated", MaterialSymbols.Block },
		{ UiIcons.NODE_TIMED_OUT, "NodeTimedOut", MaterialSymbolsFilled.TimerOff },
		{ UiIcons.NODE_TIMER, "NodeTimer", MaterialSymbolsFilled.Timer },
		{ UiIcons.NODE_UNKNOWN, "NodeUnknown", MaterialSymbols.Help },
		{ UiIcons.NODE_WAITING, "NodeWaiting", MaterialSymbolsFilled.HourglassEmpty },
		{ UiIcons.NOT_FOUND, "NotFound", MaterialSymbolsFilled.SearchOff },
		{ UiIcons.PAUSED, "Paused", MaterialSymbolsFilled.PauseCircle },
		{ UiIcons.PROBLEM, "Problem", MaterialSymbols.Error },
		{ UiIcons.REFRESH, "Refresh", MaterialSymbolsFilled.Refresh },
		{ UiIcons.RENAME, "Rename", MaterialSymbolsFilled.Edit },
		{ UiIcons.RERUN, "Rerun", MaterialSymbolsFilled.Replay },
		{ UiIcons.RESTART, "Restart", MaterialSymbolsFilled.RestartAlt },
		{ UiIcons.REVEAL, "Reveal", MaterialSymbolsFilled.Visibility },
		{ UiIcons.RUNS, "Runs", MaterialSymbolsFilled.GridOn },
		{ UiIcons.SAVE_FILTER, "SaveFilter", MaterialSymbolsFilled.BookmarkAdd },
		{ UiIcons.SEARCH, "Search", MaterialSymbolsFilled.Search },
		{ UiIcons.SIGN_IN, "SignIn", MaterialSymbolsFilled.Login },
		{ UiIcons.SIGN_OUT, "SignOut", MaterialSymbolsFilled.Logout },
		{ UiIcons.SORT_ASCENDING, "SortAscending", MaterialSymbolsFilled.ArrowUpward },
		{ UiIcons.SORT_DESCENDING, "SortDescending", MaterialSymbolsFilled.ArrowDownward },
		{ UiIcons.SORT_NONE, "SortNone", MaterialSymbolsFilled.SwapVert },
		{ UiIcons.START, "Start", MaterialSymbolsFilled.PlayArrow },
		{ UiIcons.STATUS_CANCELED, "StatusCanceled", MaterialSymbols.Block },
		{ UiIcons.STATUS_COMPLETED, "StatusCompleted", MaterialSymbolsFilled.CheckCircle },
		{ UiIcons.STATUS_CONTINUED_AS_NEW, "StatusContinuedAsNew", MaterialSymbolsFilled.Autorenew },
		{ UiIcons.STATUS_FAILED, "StatusFailed", MaterialSymbolsFilled.Error },
		{ UiIcons.STATUS_PENDING, "StatusPending", MaterialSymbols.Schedule },
		{ UiIcons.STATUS_RUNNING, "StatusRunning", MaterialSymbolsFilled.PlayCircle },
		{ UiIcons.STATUS_SUSPENDED, "StatusSuspended", MaterialSymbolsFilled.PauseCircle },
		{ UiIcons.STATUS_TERMINATED, "StatusTerminated", MaterialSymbolsFilled.StopCircle },
		{ UiIcons.STATUS_UNKNOWN, "StatusUnknown", MaterialSymbolsFilled.Help },
		{ UiIcons.SUCCESS, "Success", MaterialSymbolsFilled.CheckCircle },
		{ UiIcons.SYSTEM_MODE, "SystemMode", MaterialSymbolsFilled.BrightnessAuto },
		{ UiIcons.TASK_HUBS, "TaskHubs", MaterialSymbolsFilled.Hub },
		{ UiIcons.UNLOCKED, "Unlocked", MaterialSymbolsFilled.LockOpen },
		{ UiIcons.WARNING, "Warning", MaterialSymbolsFilled.Warning },
		{ UiIcons.WORKERS, "Workers", MaterialSymbolsFilled.Memory },
	};

	[Theory]
	[MemberData(nameof(Glyphs), DisableDiscoveryEnumeration = true)]
	public void AKey_StandsForItsGlyph(string icon, string value, IconSource glyph)
	{
		Assert.Equal(value, icon);
		Assert.Equal(glyph, UiIcons.Find(icon));
	}

	[Fact]
	public void EveryKeyOfTheClass_IsInTheTableAboveAndHasAValueOfItsOwn()
	{
		string[] keys = Keys();

		Assert.All(keys, key => Assert.False(string.IsNullOrWhiteSpace(key)));
		Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(
			Glyphs.Select(row => row.Data.Item1).Order(StringComparer.Ordinal),
			keys.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void OnlyTheseKeys_ShareAGlyph()
	{
		IEnumerable<string> shared = Keys()
			.GroupBy(key => UiIcons.Find(key))
			.Where(group => group.Count() > 1)
			.Select(group => string.Join(',', group.Order(StringComparer.Ordinal)))
			.Order(StringComparer.Ordinal);

		Assert.Equal(
		[
			"Active,StatusRunning",
			"ApprovalApproved,NodeApproved",
			"ApprovalCancelled,NodeCanceled",
			"ApprovalDenied,NodeDenied",
			"ApprovalPending,NodeWaiting",
			"ApprovalTimedOut,NodeTimedOut",
			"Approvals,NodeApproval",
			"Clone,Copy",
			"Entities,ExportHistory",
			"Failure,NodeFailed",
			"Forbidden,Locked,NodeEntityLock,NodeHeld",
			"Instances,NodeSubWorkflow",
			"LiveOff,NodeTerminated,StatusCanceled",
			"LivePolling,NodeScheduled,StatusPending",
			"NodeCompleted,StatusCompleted,Success",
			"NodeRunning,StatusContinuedAsNew",
			"NodeStart,Start",
			"Paused,StatusSuspended",
		], shared);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("delete")]
	[InlineData("<path d=\"M0 0h24v24H0z\"/>")]
	public void WhatIsNoKey_HasNoGlyph(string? icon) => Assert.Null(UiIcons.Find(icon));

	[Theory]
	[InlineData(SVG)]
	[InlineData("\r\n  <svg\n viewBox=\"0 0 24 24\"><title>a > b</title><svg x=\"1\"/></svg>\n")]
	[InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"/>")]
	public void OneSvgElement_IsDrawnAsItIs(string icon)
	{
		IRenderedComponent<UiItemIcon> drawn = Render<UiItemIcon>(parameters => parameters.Add(component => component.Icon, icon));

		AngleSharp.Dom.IElement frame = drawn.Find("span.ui-svg-icon");
		Assert.Equal("true", frame.GetAttribute("aria-hidden"));
		Assert.Equal("svg", Assert.Single(frame.Children).LocalName);
	}

	[Fact]
	public void AKeyGivenToAnItem_DrawsTheKitsGlyph()
	{
		IRenderedComponent<UiItemIcon> drawn = Render<UiItemIcon>(parameters => parameters.Add(component => component.Icon, UiIcons.DELETE));

		Assert.Single(drawn.FindAll("svg"));
		Assert.Empty(drawn.FindAll(".ui-svg-icon"));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("delete")]
	[InlineData("<path d=\"M0 0h24v24H0z\"/>")]
	[InlineData("<svg")]
	[InlineData("<svg>")]
	[InlineData("<svgx></svgx>")]
	[InlineData("<SVG></SVG>")]
	[InlineData("text<svg></svg>")]
	[InlineData("<svg></svg>text")]
	[InlineData("<!-- a --><svg></svg>")]
	[InlineData("<svg></svg><!-- a -->")]
	[InlineData("<?xml version=\"1.0\"?><svg></svg>")]
	[InlineData("<svg/><img src=\"x\"/>")]
	[InlineData("<svg></svg><script>alert(1)</script><svg></svg>")]
	[InlineData("<svg><path></svg>")]
	[InlineData("<img src=\"x\" onerror=\"alert(1)\"/>")]
	public void OtherText_DrawsNothing(string? icon)
	{
		IRenderedComponent<UiItemIcon> drawn = Render<UiItemIcon>(parameters => parameters.Add(component => component.Icon, icon));

		Assert.Equal(string.Empty, drawn.Markup.Trim());
	}

	[Fact]
	public void ANewValue_IsLookedAtAnew()
	{
		IRenderedComponent<UiItemIcon> drawn = Render<UiItemIcon>(parameters => parameters.Add(component => component.Icon, SVG));

		drawn.Render(parameters => parameters.Add(component => component.Icon, "nothing"));
		Assert.Equal(string.Empty, drawn.Markup.Trim());

		drawn.Render(parameters => parameters.Add(component => component.Icon, SVG));
		Assert.Single(drawn.FindAll(".ui-svg-icon > svg"));
	}

	private static string[] Keys()
		=> [.. typeof(UiIcons).GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(field => field.IsLiteral)
			.Select(field => (string)field.GetRawConstantValue()!)];
}
