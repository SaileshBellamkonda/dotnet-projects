// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Cli;

/// <summary>
/// Represents an executable command-line application hosted by a .NET generic host.
/// </summary>
/// <remarks>
/// <para>
/// Implementations of <see cref="IHostCommandApp"/> serve as the top-level entry point for
/// Spectre.Console-based CLI applications. The command tree is executed with services resolved from the
/// host, and the exit code is returned through <see cref="RunAsync"/>. The host is built but never started, so
/// its hosted services do not run.
/// </para>
/// <para>
/// Use <see cref="HostCommandApp.CreateApplicationBuilder"/> or <see cref="HostCommandApp.CreateEmptyApplicationBuilder"/>
/// to obtain a builder then call <c>Build()</c> to get an <see cref="IHostCommandApp"/> instance.
/// </para>
/// </remarks>
/// <seealso cref="HostCommandApp"/>
public interface IHostCommandApp
{
	/// <summary>
	/// Runs the CLI application asynchronously and returns the process exit code.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the integer exit code; <c>0</c> indicates success.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// <para>The commands are also canceled by Ctrl+C and by process exit.</para>
	/// </remarks>
	Task<int> RunAsync(CancellationToken cancellationToken = default);
}
