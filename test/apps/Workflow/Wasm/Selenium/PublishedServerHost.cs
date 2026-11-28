// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net.Sockets;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// A fake-backed API on a real Kestrel port and a published Server host, run as a child process in the WebAssembly render
/// mode, so that the browser runs what the trimmer left of the client.
/// </summary>
internal sealed class PublishedServerHost : IDisposable
{
	private const int OUTPUT_LINES = 40;
	private static readonly TimeSpan _startTimeout = TimeSpan.FromSeconds(60);

	private readonly WorkflowApiFactory _api;
	private readonly Process _process;
	private readonly Queue<string> _output;

	private PublishedServerHost(WorkflowApiFactory api, Process process, Queue<string> output, Uri baseAddress)
	{
		_api = api;
		_process = process;
		_output = output;
		BaseAddress = baseAddress;
	}

	/// <summary>Gets the address of the host.</summary>
	public Uri BaseAddress { get; }

	/// <summary>Resolves the folder of a published Server host from a path.</summary>
	/// <param name="path">An absolute path, or one relative to the repository root.</param>
	/// <returns>The absolute path of the folder.</returns>
	/// <exception cref="DirectoryNotFoundException">The repository root or the folder is not there.</exception>
	public static string ResolveFolder(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		if (Path.IsPathRooted(path))
		{
			return Path.GetFullPath(path);
		}

		DirectoryInfo? directory = new(AppContext.BaseDirectory);

		while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "dotnet-projects.slnx")))
		{
			directory = directory.Parent;
		}

		return directory is null
			? throw new DirectoryNotFoundException("The repository root, which holds dotnet-projects.slnx, was not found above " + AppContext.BaseDirectory + ".")
			: Path.GetFullPath(Path.Combine(directory.FullName, path));
	}

	/// <summary>Starts the API and the published host.</summary>
	/// <param name="folder">The folder of the published Server host.</param>
	/// <param name="store">The store behind the API.</param>
	/// <param name="client">The client behind the API.</param>
	/// <returns>The running pair.</returns>
	/// <exception cref="InvalidOperationException">The host did not answer in time or ended; the message holds its last output.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned host owns what is created here.")]
	public static PublishedServerHost Start(string folder, FakeWorkflowStore store, FakeWorkflowClient client)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(folder);

		string assembly = Path.Combine(folder, "GoldBull.Apps.Workflow.Server.dll");

		if (!File.Exists(assembly))
		{
			throw new FileNotFoundException("The published Server host is not in the folder.", assembly);
		}

		WorkflowApiFactory api = new(WorkflowApiFactory.UnsecuredSettings());
		Process? process = null;

		try
		{
			Uri apiBaseAddress = api.StartOnRealKestrelServer(store, client);
			Uri address = new($"http://127.0.0.1:{FreePort()}/");
			Queue<string> output = new();

			ProcessStartInfo start = new(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
			{
				WorkingDirectory = folder,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
			};
			start.ArgumentList.Add(assembly);
			start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
			start.Environment["Authentication__Mode"] = "Development";
			start.Environment["Ui__RenderMode"] = "WebAssembly";
			start.Environment["Ui__UseFontCdn"] = "false";
			start.Environment["WorkflowApi__BaseAddress"] = apiBaseAddress.ToString();
			start.Environment["ASPNETCORE_URLS"] = address.ToString().TrimEnd('/');

			process = new Process { StartInfo = start };
			process.OutputDataReceived += (_, e) => Remember(output, e.Data);
			process.ErrorDataReceived += (_, e) => Remember(output, e.Data);
			process.Start();
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();

			WaitUntilAnswering(process, address, output);

			return new PublishedServerHost(api, process, output, address);
		}
		catch
		{
			Stop(process);
			api.Dispose();

			throw;
		}
	}

	/// <summary>Gets the last lines the host wrote.</summary>
	/// <returns>The lines, oldest first.</returns>
	public string LastOutput()
	{
		return Tail(_output);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		Stop(_process);
		_api.Dispose();
	}

	private static int FreePort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();

		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}

	private static void Remember(Queue<string> output, string? line)
	{
		if (line is null)
		{
			return;
		}

		lock (output)
		{
			output.Enqueue(line);

			while (output.Count > OUTPUT_LINES)
			{
				output.Dequeue();
			}
		}
	}

	private static string Tail(Queue<string> output)
	{
		lock (output)
		{
			return string.Join(Environment.NewLine, output);
		}
	}

	private static void WaitUntilAnswering(Process process, Uri address, Queue<string> output)
	{
		using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(5) };
		Stopwatch clock = Stopwatch.StartNew();

		while (clock.Elapsed < _startTimeout)
		{
			if (process.HasExited)
			{
				throw new InvalidOperationException($"The published host ended with the exit code {process.ExitCode}. Its last output:{Environment.NewLine}{Tail(output)}");
			}

			try
			{
				using HttpResponseMessage response = http.GetAsync(address).GetAwaiter().GetResult();

				return;
			}
			catch (HttpRequestException)
			{
				// Not listening yet.
			}
			catch (TaskCanceledException)
			{
				// Listening, but the first request is still being served.
			}

			Thread.Sleep(TimeSpan.FromMilliseconds(250));
		}

		throw new InvalidOperationException($"The published host did not answer {address} within {_startTimeout.TotalSeconds:0} seconds. Its last output:{Environment.NewLine}{Tail(output)}");
	}

	private static void Stop(Process? process)
	{
		if (process is null)
		{
			return;
		}

		try
		{
			if (!process.HasExited)
			{
				process.Kill(entireProcessTree: true);
				process.WaitForExit(TimeSpan.FromSeconds(10));
			}
		}
		catch (InvalidOperationException)
		{
			// It ended in the meantime.
		}
		finally
		{
			process.Dispose();
		}
	}
}
