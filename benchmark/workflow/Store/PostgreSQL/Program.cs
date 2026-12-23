// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Reports;

// Monitoring: each invocation is a long burst of I/O, so there is no overhead to subtract or invocation count to search for.
// A default job is changed by options such as --warmupCount and --iterationCount, not joined by a second job.
Job job = Job.Default
	.WithStrategy(RunStrategy.Monitoring)
	.WithWarmupCount(3)
	.WithIterationCount(15)
	.AsDefault();

// The project BenchmarkDotNet generates does not import this repository's build files, so it would build with the SourceLink
// of the SDK, which refuses the commit hash of a SHA-256 repository. A mutator reaches every job.
Job generatedBuild = Job.Default.WithArguments([new MsBuildArgument("/p:SuppressImplicitGitSourceLink=true")]).AsMutator();

IEnumerable<Summary> summaries = BenchmarkSwitcher
	.FromAssembly(typeof(GoldBull.Workflow.Store.DispatchBenchmarks).Assembly)
	.Run(args, DefaultConfig.Instance.AddJob(job).AddJob(generatedBuild).AddColumn(StatisticColumn.OperationsPerSecond));

// BenchmarkDotNet itself exits with 0 when a benchmark fails.
return summaries.Any(static summary => summary.HasCriticalValidationErrors || summary.Reports.Any(static report => !report.Success)) ? 1 : 0;
