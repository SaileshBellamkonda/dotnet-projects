// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

using GoldBull.AgentDotNet.Execution.Coverage;
using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Projects;

namespace GoldBull.AgentDotNet.Execution.Build;

/// <summary>
/// The one lock of a work tree, held by every operation that builds or rewrites build outputs.
/// </summary>
/// <remarks>
/// <para>
/// Such operations share the build log, the build records and the outputs below <c>obj</c>, so two of them never run at
/// once, whether they are processes of their own or calls in one process.
/// </para>
/// <para>
/// The lock is a file opened without sharing, which the operating system releases when the process that holds it ends in
/// any way. The lock is not reentrant: an operation that is part of another one must not take it again.
/// </para>
/// </remarks>
internal sealed class WorkTreeLock : IDisposable
{
	/// <summary>
	/// The variable that tells a command which locks the commands that started it hold, one path on each line.
	/// </summary>
	public const string HELD_VARIABLE = "AGENTDOTNET_HELD_LOCKS";

	private static readonly TimeSpan _interval = TimeSpan.FromMilliseconds(200);
	private static readonly ConcurrentDictionary<string, byte> _held = new(PathResolver.Comparer);

	private readonly FileStream? _file;

	private WorkTreeLock(FileStream? file = null, bool waited = false, string? failure = null)
	{
		_file = file;
		Waited = waited;
		Failure = failure;
	}

	/// <summary>
	/// Gets a value that stands for an operation that needs no lock.
	/// </summary>
	public static WorkTreeLock None { get; } = new();

	/// <summary>
	/// Gets whether another holder was waited for, so that what was read before may be out of date.
	/// </summary>
	public bool Waited { get; }

	/// <summary>
	/// Gets why the lock is not held, or <see langword="null"/> when it is.
	/// </summary>
	public string? Failure { get; }

	/// <summary>
	/// Gets the locks to tell a started process about: those of this process and those it was told about itself.
	/// </summary>
	public static string? Inherit(string? inherited)
		=> _held.IsEmpty ? inherited : string.Join('\n', _held.Keys.Concat(Split(inherited)).Distinct(PathResolver.Comparer));

	/// <summary>
	/// Takes the lock of a work tree, waiting at most <see cref="ExecutionSettings.LockWait"/> for another holder.
	/// </summary>
	public static Task<WorkTreeLock> AcquireAsync(string root, ExecutionSettings settings, CancellationToken cancellationToken)
		=> AcquireAsync(root, settings, Environment.GetEnvironmentVariable(HELD_VARIABLE), cancellationToken);

	internal static async Task<WorkTreeLock> AcquireAsync(string root, ExecutionSettings settings, string? inherited, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		string path;
		try
		{
			path = Path.Join(CoverageMapStore.PrepareFolder(Path.GetFullPath(root)), "build.lock");
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return CannotMake(exception);
		}

		long start = Stopwatch.GetTimestamp();
		bool waited = false;
		while (true)
		{
			try
			{
				FileStream file = new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
				_ = _held.TryAdd(path, 0);
				return new WorkTreeLock(file, waited);
			}
			catch (IOException) when (File.Exists(path))
			{
				// Held by another operation.
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				return CannotMake(exception);
			}

			// The holder waits for this process, so waiting for the holder would end in neither.
			if (Split(inherited).Contains(path, PathResolver.Comparer))
			{
				return new WorkTreeLock(failure: "This command was started by an agentdotnet command that works on this work tree, so it cannot run before that one ends.");
			}

			TimeSpan left = settings.LockWait - Stopwatch.GetElapsedTime(start);
			if (left <= TimeSpan.Zero)
			{
				return new WorkTreeLock(failure: string.Create(
					CultureInfo.InvariantCulture,
					$"Another agentdotnet command was still working on this work tree after {settings.LockWait.TotalSeconds:0} seconds, so nothing was built, run or checked."));
			}

			if (!waited)
			{
				waited = true;
				settings.Notice?.Invoke(string.Create(
					CultureInfo.InvariantCulture,
					$"waiting for another agentdotnet command on this work tree, for at most {settings.LockWait.TotalSeconds:0} seconds."));
			}

			await Task.Delay(left < _interval ? left : _interval, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_file is null)
		{
			return;
		}

		// Forgotten first: after the file closes another holder in this process may add the same path.
		_ = _held.TryRemove(_file.Name, out _);
		_file.Dispose();
	}

	private static WorkTreeLock CannotMake(Exception exception)
		=> new(failure: SecretRedactor.Redact("The lock of the work tree cannot be made below obj/agentdotnet: " + exception.Message));

	private static string[] Split(string? paths) => paths?.Split('\n', StringSplitOptions.RemoveEmptyEntries) ?? [];
}
