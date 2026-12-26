// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

global using System;
global using System.Collections.Generic;
global using System.Linq;
global using System.Net;
global using System.Threading.Tasks;

global using Amazon.CloudWatchLogs;
global using Amazon.CloudWatchLogs.Model;
global using Amazon.DynamoDBv2;
global using Amazon.DynamoDBv2.Model;
global using Amazon.Runtime;
global using Amazon.S3;
global using Amazon.SimpleNotificationService;
global using Amazon.SQS;

global using GoldBull.Berth.Configurations;
global using GoldBull.Berth.Testing;

global using Xunit;
