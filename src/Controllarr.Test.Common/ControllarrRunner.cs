using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Xml.Linq;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Extensions;
using Controllarr.Common.Processes;
using Controllarr.Common.Serializer;
using Controllarr.Core.Configuration;
using Controllarr.Core.Datastore;
using NLog;
using NUnit.Framework;
using RestSharp;

namespace Controllarr.Test.Common
{
    public class ControllarrRunner
    {
        private readonly IProcessProvider _processProvider;
        private readonly IRestClient _restClient;
        private Process _nzbDroneProcess;
        private bool _enableAuth;

        public string AppData { get; private set; }
        public string ApiKey { get; private set; }
        public PostgresOptions PostgresOptions { get; private set; }
        public int Port { get; private set; }
        public string XemMockUrl { get; set; }

        public ControllarrRunner(Logger logger, PostgresOptions postgresOptions, int port = 7050)
        {
            _processProvider = new ProcessProvider(logger);
            _restClient = new RestClient($"http://localhost:{port}/api/v3");

            PostgresOptions = postgresOptions;
            Port = port;
        }

        public void Start(bool enableAuth = false)
        {
            _enableAuth = enableAuth;
            AppData = Path.Combine(TestContext.CurrentContext.TestDirectory, "_intg_" + TestBase.GetUID());
            Directory.CreateDirectory(AppData);

            GenerateConfigFile(enableAuth);

            string consoleExe;
            if (OsInfo.IsWindows)
            {
                consoleExe = "Controllarr.Console.exe";
            }
            else
            {
                consoleExe = "Controllarr";
            }

            var candidatePaths = new[]
            {
                Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "_output", "net10.0", consoleExe),
                Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "_output", "net10.0", consoleExe),
                Path.Combine(TestContext.CurrentContext.TestDirectory, "bin", consoleExe)
            };

            var executablePath = candidatePaths[0];
            foreach (var candidate in candidatePaths)
            {
                if (File.Exists(candidate))
                {
                    executablePath = candidate;
                    break;
                }
            }

            Start(executablePath);

            while (true)
            {
                _nzbDroneProcess.Refresh();

                if (_nzbDroneProcess.HasExited)
                {
                    Assert.Fail("Process has exited");
                }

                var request = new RestRequest("system/status");
                request.AddHeader("Authorization", ApiKey);
                request.AddHeader("X-Api-Key", ApiKey);

                var statusCall = _restClient.Get(request);

                if (statusCall.ResponseStatus == ResponseStatus.Completed)
                {
                    TestContext.Progress.WriteLine($"Controllarr {Port} is started. Running Tests");
                    return;
                }

                TestContext.Progress.WriteLine("Waiting for Controllarr to start. Response Status : {0}  [{1}] {2}", statusCall.ResponseStatus, statusCall.StatusDescription, statusCall.ErrorException.Message);

                Thread.Sleep(500);
            }
        }

        public void Kill()
        {
            try
            {
                if (_nzbDroneProcess != null)
                {
                    _nzbDroneProcess.Refresh();
                    if (_nzbDroneProcess.HasExited)
                    {
                        var log = File.ReadAllLines(Path.Combine(AppData, "logs", "Controllarr.trace.txt"));
                        var output = log.Join(Environment.NewLine);
                        TestContext.Progress.WriteLine("Process has exited prematurely: ExitCode={0} Output:\n{1}", _nzbDroneProcess.ExitCode, output);
                    }

                    _processProvider.Kill(_nzbDroneProcess.Id);
                }
            }
            catch (InvalidOperationException)
            {
                // May happen if the process closes while being closed
            }

            TestBase.DeleteTempFolder(AppData);
        }

        public void KillAll()
        {
            try
            {
                if (_nzbDroneProcess != null)
                {
                    _processProvider.Kill(_nzbDroneProcess.Id);
                }

                _processProvider.KillAll(ProcessProvider.CONTROLLARR_CONSOLE_PROCESS_NAME);
                _processProvider.KillAll(ProcessProvider.CONTROLLARR_PROCESS_NAME);
            }
            catch (InvalidOperationException)
            {
                // May happen if the process closes while being closed
            }

            TestBase.DeleteTempFolder(AppData);
        }

        private void Start(string outputControllarrConsoleExe)
        {
            StringDictionary envVars = new();
            if (!_enableAuth)
            {
                envVars.Add("Controllarr__Auth__Method", "None");
            }

            if (!string.IsNullOrEmpty(XemMockUrl))
            {
                envVars.Add("CONTROLLARR_XEM_URL", XemMockUrl);
                TestContext.Progress.WriteLine("Setting CONTROLLARR_XEM_URL to {0}", XemMockUrl);
            }

            if (PostgresOptions?.Host != null)
            {
                envVars.Add("Controllarr__Postgres__Host", PostgresOptions.Host);
                envVars.Add("Controllarr__Postgres__Port", PostgresOptions.Port.ToString());
                envVars.Add("Controllarr__Postgres__User", PostgresOptions.User);
                envVars.Add("Controllarr__Postgres__Password", PostgresOptions.Password);
                envVars.Add("Controllarr__Postgres__MainDb", PostgresOptions.MainDb);
                envVars.Add("Controllarr__Postgres__LogDb", PostgresOptions.LogDb);

                TestContext.Progress.WriteLine("Using env vars:\n{0}", envVars.ToJson());
            }

            TestContext.Progress.WriteLine("Starting instance from {0} on port {1}", outputControllarrConsoleExe, Port);

            var args = "-nobrowser -nosingleinstancecheck -data=\"" + AppData + "\"";
            _nzbDroneProcess = _processProvider.Start(outputControllarrConsoleExe, args, envVars, OnOutputDataReceived, OnOutputDataReceived);
        }

        private void OnOutputDataReceived(string data)
        {
            TestContext.Progress.WriteLine($" [{Port}] > " + data);

            if (data.Contains("Press enter to exit"))
            {
                _nzbDroneProcess.StandardInput.WriteLine(" ");
            }
        }

        private void GenerateConfigFile(bool enableAuth)
        {
            var configFile = Path.Combine(AppData, "config.xml");

            // Generate and set the api key so we don't have to poll the config file
            var apiKey = Guid.NewGuid().ToString().Replace("-", "");

            var xDoc = new XDocument(
                new XDeclaration("1.0", "utf-8", "yes"),
                new XElement(ConfigFileProvider.CONFIG_ELEMENT_NAME,
                             new XElement(nameof(ConfigFileProvider.ApiKey), apiKey),
                             new XElement(nameof(ConfigFileProvider.LogLevel), "trace"),
                             new XElement(nameof(ConfigFileProvider.AnalyticsEnabled), false),
                             new XElement(nameof(ConfigFileProvider.AuthenticationMethod), enableAuth ? "Forms" : "None"),
                             new XElement(nameof(ConfigFileProvider.AuthenticationRequired), "DisabledForLocalAddresses"),
                             new XElement(nameof(ConfigFileProvider.AllowedHosts), "localhost"),
                             new XElement(nameof(ConfigFileProvider.Port), Port)));

            var data = xDoc.ToString();

            File.WriteAllText(configFile, data);

            ApiKey = apiKey;
        }

        public static void EnsureUiContent()
        {
            // Writes a dummy CSS file for testing static resources, since neither debug nor
            // release builds ship one as part of running the integration tests. Called once
            // per test assembly via a SetUpFixture so parallel fixtures don't race on the
            // shared file.

            var contentDirectories = new[]
            {
                Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "_output", "UI", "Content"),
                Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "_output", "net10.0", "UI", "Content"),
                Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "_output", "UI", "Content"),
                Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "_output", "net10.0", "UI", "Content"),
                Path.Combine(TestContext.CurrentContext.TestDirectory, "bin", "UI", "Content")
            };

            foreach (var contentDirectory in contentDirectories)
            {
                var stylesPath = Path.Combine(contentDirectory, "styles.css");
                var uiDirectory = Path.GetDirectoryName(contentDirectory);
                var indexPath = Path.Combine(uiDirectory, "index.html");

                Directory.CreateDirectory(contentDirectory);

                if (!File.Exists(stylesPath))
                {
                    File.WriteAllText(stylesPath, ".test { display: flex; }");
                }

                if (!File.Exists(indexPath))
                {
                    File.WriteAllText(indexPath, "<!DOCTYPE html><html><head></head><body>Controllarr</body></html>");
                }
            }
        }
    }
}
