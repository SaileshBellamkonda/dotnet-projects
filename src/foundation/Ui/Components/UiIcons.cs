// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Lumeo.Icons;

namespace GoldBull.Ui.Components;

/// <summary>
/// The icons of the user interface, one key for each meaning.
/// </summary>
/// <remarks>
/// <para>
/// A component takes an icon as one of these keys and draws what <see cref="Find"/> returns for it, so which glyph set
/// is used is decided here alone. Two keys may share a glyph; each can then change without the other.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants follow the UPPER_SNAKE_CASE convention.")]
public static class UiIcons
{
	/// <summary>The icon for: account.</summary>
	public const string ACCOUNT = "Account";

	/// <summary>The icon for: active.</summary>
	public const string ACTIVE = "Active";

	/// <summary>The icon for: api keys.</summary>
	public const string API_KEYS = "ApiKeys";

	/// <summary>The icon for: approval approved.</summary>
	public const string APPROVAL_APPROVED = "ApprovalApproved";

	/// <summary>The icon for: approval cancelled.</summary>
	public const string APPROVAL_CANCELLED = "ApprovalCancelled";

	/// <summary>The icon for: approval denied.</summary>
	public const string APPROVAL_DENIED = "ApprovalDenied";

	/// <summary>The icon for: approval pending.</summary>
	public const string APPROVAL_PENDING = "ApprovalPending";

	/// <summary>The icon for: approval timed out.</summary>
	public const string APPROVAL_TIMED_OUT = "ApprovalTimedOut";

	/// <summary>The icon for: approvals.</summary>
	public const string APPROVALS = "Approvals";

	/// <summary>The icon for: check.</summary>
	public const string CHECK = "Check";

	/// <summary>The icon for: clean up.</summary>
	public const string CLEAN_UP = "CleanUp";

	/// <summary>The icon for: clone.</summary>
	public const string CLONE = "Clone";

	/// <summary>The icon for: close.</summary>
	public const string CLOSE = "Close";

	/// <summary>The icon for: collapse.</summary>
	public const string COLLAPSE = "Collapse";

	/// <summary>The icon for: collapse all.</summary>
	public const string COLLAPSE_ALL = "CollapseAll";

	/// <summary>The icon for: conceal.</summary>
	public const string CONCEAL = "Conceal";

	/// <summary>The icon for: copy.</summary>
	public const string COPY = "Copy";

	/// <summary>The icon for: dark mode.</summary>
	public const string DARK_MODE = "DarkMode";

	/// <summary>The icon for: dashboard.</summary>
	public const string DASHBOARD = "Dashboard";

	/// <summary>The icon for: delete.</summary>
	public const string DELETE = "Delete";

	/// <summary>The icon for: empty.</summary>
	public const string EMPTY = "Empty";

	/// <summary>The icon for: entities.</summary>
	public const string ENTITIES = "Entities";

	/// <summary>The icon for: expand.</summary>
	public const string EXPAND = "Expand";

	/// <summary>The icon for: expand all.</summary>
	public const string EXPAND_ALL = "ExpandAll";

	/// <summary>The icon for: export graph.</summary>
	public const string EXPORT_GRAPH = "ExportGraph";

	/// <summary>The icon for: export history.</summary>
	public const string EXPORT_HISTORY = "ExportHistory";

	/// <summary>The icon for: failure.</summary>
	public const string FAILURE = "Failure";

	/// <summary>The icon for: feature off.</summary>
	public const string FEATURE_OFF = "FeatureOff";

	/// <summary>The icon for: filter.</summary>
	public const string FILTER = "Filter";

	/// <summary>The icon for: forbidden.</summary>
	public const string FORBIDDEN = "Forbidden";

	/// <summary>The icon for: info.</summary>
	public const string INFO = "Info";

	/// <summary>The icon for: instances.</summary>
	public const string INSTANCES = "Instances";

	/// <summary>The icon for: light mode.</summary>
	public const string LIGHT_MODE = "LightMode";

	/// <summary>The icon for: live connecting.</summary>
	public const string LIVE_CONNECTING = "LiveConnecting";

	/// <summary>The icon for: live off.</summary>
	public const string LIVE_OFF = "LiveOff";

	/// <summary>The icon for: live on.</summary>
	public const string LIVE_ON = "LiveOn";

	/// <summary>The icon for: live polling.</summary>
	public const string LIVE_POLLING = "LivePolling";

	/// <summary>The icon for: locked.</summary>
	public const string LOCKED = "Locked";

	/// <summary>The icon for: maintenance.</summary>
	public const string MAINTENANCE = "Maintenance";

	/// <summary>The icon for: menu.</summary>
	public const string MENU = "Menu";

	/// <summary>The icon for: neutral.</summary>
	public const string NEUTRAL = "Neutral";

	/// <summary>The icon for: node approval.</summary>
	public const string NODE_APPROVAL = "NodeApproval";

	/// <summary>The icon for: node approved.</summary>
	public const string NODE_APPROVED = "NodeApproved";

	/// <summary>The icon for: node canceled.</summary>
	public const string NODE_CANCELED = "NodeCanceled";

	/// <summary>The icon for: node completed.</summary>
	public const string NODE_COMPLETED = "NodeCompleted";

	/// <summary>The icon for: node continued as new.</summary>
	public const string NODE_CONTINUED_AS_NEW = "NodeContinuedAsNew";

	/// <summary>The icon for: node denied.</summary>
	public const string NODE_DENIED = "NodeDenied";

	/// <summary>The icon for: node end.</summary>
	public const string NODE_END = "NodeEnd";

	/// <summary>The icon for: node entity call.</summary>
	public const string NODE_ENTITY_CALL = "NodeEntityCall";

	/// <summary>The icon for: node entity lock.</summary>
	public const string NODE_ENTITY_LOCK = "NodeEntityLock";

	/// <summary>The icon for: node event wait.</summary>
	public const string NODE_EVENT_WAIT = "NodeEventWait";

	/// <summary>The icon for: node failed.</summary>
	public const string NODE_FAILED = "NodeFailed";

	/// <summary>The icon for: node held.</summary>
	public const string NODE_HELD = "NodeHeld";

	/// <summary>The icon for: node pending.</summary>
	public const string NODE_PENDING = "NodePending";

	/// <summary>The icon for: node queued.</summary>
	public const string NODE_QUEUED = "NodeQueued";

	/// <summary>The icon for: node running.</summary>
	public const string NODE_RUNNING = "NodeRunning";

	/// <summary>The icon for: node scheduled.</summary>
	public const string NODE_SCHEDULED = "NodeScheduled";

	/// <summary>The icon for: node start.</summary>
	public const string NODE_START = "NodeStart";

	/// <summary>The icon for: node step.</summary>
	public const string NODE_STEP = "NodeStep";

	/// <summary>The icon for: node sub workflow.</summary>
	public const string NODE_SUB_WORKFLOW = "NodeSubWorkflow";

	/// <summary>The icon for: node terminated.</summary>
	public const string NODE_TERMINATED = "NodeTerminated";

	/// <summary>The icon for: node timed out.</summary>
	public const string NODE_TIMED_OUT = "NodeTimedOut";

	/// <summary>The icon for: node timer.</summary>
	public const string NODE_TIMER = "NodeTimer";

	/// <summary>The icon for: node unknown.</summary>
	public const string NODE_UNKNOWN = "NodeUnknown";

	/// <summary>The icon for: node waiting.</summary>
	public const string NODE_WAITING = "NodeWaiting";

	/// <summary>The icon for: not found.</summary>
	public const string NOT_FOUND = "NotFound";

	/// <summary>The icon for: paused.</summary>
	public const string PAUSED = "Paused";

	/// <summary>The icon for: problem.</summary>
	public const string PROBLEM = "Problem";

	/// <summary>The icon for: refresh.</summary>
	public const string REFRESH = "Refresh";

	/// <summary>The icon for: rename.</summary>
	public const string RENAME = "Rename";

	/// <summary>The icon for: rerun.</summary>
	public const string RERUN = "Rerun";

	/// <summary>The icon for: restart.</summary>
	public const string RESTART = "Restart";

	/// <summary>The icon for: reveal.</summary>
	public const string REVEAL = "Reveal";

	/// <summary>The icon for: runs.</summary>
	public const string RUNS = "Runs";

	/// <summary>The icon for: save filter.</summary>
	public const string SAVE_FILTER = "SaveFilter";

	/// <summary>The icon for: search.</summary>
	public const string SEARCH = "Search";

	/// <summary>The icon for: sign in.</summary>
	public const string SIGN_IN = "SignIn";

	/// <summary>The icon for: sign out.</summary>
	public const string SIGN_OUT = "SignOut";

	/// <summary>The icon for: sort ascending.</summary>
	public const string SORT_ASCENDING = "SortAscending";

	/// <summary>The icon for: sort descending.</summary>
	public const string SORT_DESCENDING = "SortDescending";

	/// <summary>The icon for: sort none.</summary>
	public const string SORT_NONE = "SortNone";

	/// <summary>The icon for: start.</summary>
	public const string START = "Start";

	/// <summary>The icon for: status canceled.</summary>
	public const string STATUS_CANCELED = "StatusCanceled";

	/// <summary>The icon for: status completed.</summary>
	public const string STATUS_COMPLETED = "StatusCompleted";

	/// <summary>The icon for: status continued as new.</summary>
	public const string STATUS_CONTINUED_AS_NEW = "StatusContinuedAsNew";

	/// <summary>The icon for: status failed.</summary>
	public const string STATUS_FAILED = "StatusFailed";

	/// <summary>The icon for: status pending.</summary>
	public const string STATUS_PENDING = "StatusPending";

	/// <summary>The icon for: status running.</summary>
	public const string STATUS_RUNNING = "StatusRunning";

	/// <summary>The icon for: status suspended.</summary>
	public const string STATUS_SUSPENDED = "StatusSuspended";

	/// <summary>The icon for: status terminated.</summary>
	public const string STATUS_TERMINATED = "StatusTerminated";

	/// <summary>The icon for: status unknown.</summary>
	public const string STATUS_UNKNOWN = "StatusUnknown";

	/// <summary>The icon for: success.</summary>
	public const string SUCCESS = "Success";

	/// <summary>The icon for: system mode.</summary>
	public const string SYSTEM_MODE = "SystemMode";

	/// <summary>The icon for: task hubs.</summary>
	public const string TASK_HUBS = "TaskHubs";

	/// <summary>The icon for: unlocked.</summary>
	public const string UNLOCKED = "Unlocked";

	/// <summary>The icon for: warning.</summary>
	public const string WARNING = "Warning";

	/// <summary>The icon for: workers.</summary>
	public const string WORKERS = "Workers";

	/// <summary>
	/// Gets the glyph of an icon key.
	/// </summary>
	/// <param name="icon">One of the keys of this class.</param>
	/// <returns>
	/// The glyph, or <see langword="null"/> when <paramref name="icon"/> is <see langword="null"/> or no key of this
	/// class; a component then draws no icon.
	/// </returns>
	// Written out rather than looked up by reflection: trimming keeps only the glyphs named here.
	public static IconSource? Find(string? icon) => icon switch
	{
		ACCOUNT => MaterialSymbolsFilled.AccountCircle,
		ACTIVE => MaterialSymbolsFilled.PlayCircle,
		API_KEYS => MaterialSymbolsFilled.Key,
		APPROVAL_APPROVED => MaterialSymbolsFilled.ThumbUp,
		APPROVAL_CANCELLED => MaterialSymbolsFilled.DoNotDisturbOn,
		APPROVAL_DENIED => MaterialSymbolsFilled.ThumbDown,
		APPROVAL_PENDING => MaterialSymbolsFilled.HourglassEmpty,
		APPROVAL_TIMED_OUT => MaterialSymbolsFilled.TimerOff,
		APPROVALS => MaterialSymbolsFilled.HowToReg,
		CHECK => MaterialSymbolsFilled.Check,
		CLEAN_UP => MaterialSymbolsFilled.CleaningServices,
		CLONE => MaterialSymbols.ContentCopy,
		CLOSE => MaterialSymbolsFilled.Close,
		COLLAPSE => MaterialSymbolsFilled.KeyboardArrowDown,
		COLLAPSE_ALL => MaterialSymbolsFilled.UnfoldLess,
		CONCEAL => MaterialSymbolsFilled.VisibilityOff,
		COPY => MaterialSymbols.ContentCopy,
		DARK_MODE => MaterialSymbolsFilled.DarkMode,
		DASHBOARD => MaterialSymbolsFilled.Dashboard,
		DELETE => MaterialSymbolsFilled.Delete,
		EMPTY => MaterialSymbolsFilled.Inbox,
		ENTITIES => MaterialSymbolsFilled.DataObject,
		EXPAND => MaterialSymbolsFilled.ChevronRight,
		EXPAND_ALL => MaterialSymbolsFilled.UnfoldMore,
		EXPORT_GRAPH => MaterialSymbolsFilled.Image,
		EXPORT_HISTORY => MaterialSymbolsFilled.DataObject,
		FAILURE => MaterialSymbolsFilled.Cancel,
		FEATURE_OFF => MaterialSymbolsFilled.ExtensionOff,
		FILTER => MaterialSymbolsFilled.FilterList,
		FORBIDDEN => MaterialSymbolsFilled.Lock,
		INFO => MaterialSymbolsFilled.Info,
		INSTANCES => MaterialSymbolsFilled.AccountTree,
		LIGHT_MODE => MaterialSymbolsFilled.LightMode,
		LIVE_CONNECTING => MaterialSymbolsFilled.Sync,
		LIVE_OFF => MaterialSymbols.Block,
		LIVE_ON => MaterialSymbolsFilled.Sensors,
		LIVE_POLLING => MaterialSymbols.Schedule,
		LOCKED => MaterialSymbolsFilled.Lock,
		MAINTENANCE => MaterialSymbolsFilled.Build,
		MENU => MaterialSymbolsFilled.Menu,
		NEUTRAL => MaterialSymbolsFilled.Circle,
		NODE_APPROVAL => MaterialSymbolsFilled.HowToReg,
		NODE_APPROVED => MaterialSymbolsFilled.ThumbUp,
		NODE_CANCELED => MaterialSymbolsFilled.DoNotDisturbOn,
		NODE_COMPLETED => MaterialSymbolsFilled.CheckCircle,
		NODE_CONTINUED_AS_NEW => MaterialSymbolsFilled.Redo,
		NODE_DENIED => MaterialSymbolsFilled.ThumbDown,
		NODE_END => MaterialSymbolsFilled.Flag,
		NODE_ENTITY_CALL => MaterialSymbolsFilled.Storage,
		NODE_ENTITY_LOCK => MaterialSymbolsFilled.Lock,
		NODE_EVENT_WAIT => MaterialSymbolsFilled.Notifications,
		NODE_FAILED => MaterialSymbolsFilled.Cancel,
		NODE_HELD => MaterialSymbolsFilled.Lock,
		NODE_PENDING => MaterialSymbolsFilled.RadioButtonUnchecked,
		NODE_QUEUED => MaterialSymbolsFilled.LibraryAdd,
		NODE_RUNNING => MaterialSymbolsFilled.Autorenew,
		NODE_SCHEDULED => MaterialSymbols.Schedule,
		NODE_START => MaterialSymbolsFilled.PlayArrow,
		NODE_STEP => MaterialSymbolsFilled.Bolt,
		NODE_SUB_WORKFLOW => MaterialSymbolsFilled.AccountTree,
		NODE_TERMINATED => MaterialSymbols.Block,
		NODE_TIMED_OUT => MaterialSymbolsFilled.TimerOff,
		NODE_TIMER => MaterialSymbolsFilled.Timer,
		NODE_UNKNOWN => MaterialSymbols.Help,
		NODE_WAITING => MaterialSymbolsFilled.HourglassEmpty,
		NOT_FOUND => MaterialSymbolsFilled.SearchOff,
		PAUSED => MaterialSymbolsFilled.PauseCircle,
		PROBLEM => MaterialSymbols.Error,
		REFRESH => MaterialSymbolsFilled.Refresh,
		RENAME => MaterialSymbolsFilled.Edit,
		RERUN => MaterialSymbolsFilled.Replay,
		RESTART => MaterialSymbolsFilled.RestartAlt,
		REVEAL => MaterialSymbolsFilled.Visibility,
		RUNS => MaterialSymbolsFilled.GridOn,
		SAVE_FILTER => MaterialSymbolsFilled.BookmarkAdd,
		SEARCH => MaterialSymbolsFilled.Search,
		SIGN_IN => MaterialSymbolsFilled.Login,
		SIGN_OUT => MaterialSymbolsFilled.Logout,
		SORT_ASCENDING => MaterialSymbolsFilled.ArrowUpward,
		SORT_DESCENDING => MaterialSymbolsFilled.ArrowDownward,
		SORT_NONE => MaterialSymbolsFilled.SwapVert,
		START => MaterialSymbolsFilled.PlayArrow,
		STATUS_CANCELED => MaterialSymbols.Block,
		STATUS_COMPLETED => MaterialSymbolsFilled.CheckCircle,
		STATUS_CONTINUED_AS_NEW => MaterialSymbolsFilled.Autorenew,
		STATUS_FAILED => MaterialSymbolsFilled.Error,
		STATUS_PENDING => MaterialSymbols.Schedule,
		STATUS_RUNNING => MaterialSymbolsFilled.PlayCircle,
		STATUS_SUSPENDED => MaterialSymbolsFilled.PauseCircle,
		STATUS_TERMINATED => MaterialSymbolsFilled.StopCircle,
		STATUS_UNKNOWN => MaterialSymbolsFilled.Help,
		SUCCESS => MaterialSymbolsFilled.CheckCircle,
		SYSTEM_MODE => MaterialSymbolsFilled.BrightnessAuto,
		TASK_HUBS => MaterialSymbolsFilled.Hub,
		UNLOCKED => MaterialSymbolsFilled.LockOpen,
		WARNING => MaterialSymbolsFilled.Warning,
		WORKERS => MaterialSymbolsFilled.Memory,
		_ => null,
	};
}
