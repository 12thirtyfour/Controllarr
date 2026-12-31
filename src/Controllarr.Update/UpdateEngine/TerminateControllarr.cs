using System;
using Controllarr.Common;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Processes;
using NLog;
using IServiceProvider = Controllarr.Common.IServiceProvider;

namespace Controllarr.Update.UpdateEngine
{
    public interface ITerminateControllarr
    {
        void Terminate(int processId);
    }

    public class TerminateControllarr : ITerminateControllarr
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly IProcessProvider _processProvider;
        private readonly Logger _logger;

        public TerminateControllarr(IServiceProvider serviceProvider, IProcessProvider processProvider, Logger logger)
        {
            _serviceProvider = serviceProvider;
            _processProvider = processProvider;
            _logger = logger;
        }

        public void Terminate(int processId)
        {
            if (OsInfo.IsWindows)
            {
                _logger.Info("Stopping all running services");

                if (_serviceProvider.ServiceExist(ServiceProvider.SERVICE_NAME)
                    && _serviceProvider.IsServiceRunning(ServiceProvider.SERVICE_NAME))
                {
                    try
                    {
                        _logger.Info("Controllarr Service is installed and running");
                        _serviceProvider.Stop(ServiceProvider.SERVICE_NAME);
                    }
                    catch (Exception e)
                    {
                        _logger.Error(e, "couldn't stop service");
                    }
                }

                _logger.Info("Killing all running processes");

                _processProvider.KillAll(ProcessProvider.CONTROLLARR_CONSOLE_PROCESS_NAME);
                _processProvider.KillAll(ProcessProvider.CONTROLLARR_PROCESS_NAME);
            }
            else
            {
                _logger.Info("Killing all running processes");

                _processProvider.KillAll(ProcessProvider.CONTROLLARR_CONSOLE_PROCESS_NAME);
                _processProvider.KillAll(ProcessProvider.CONTROLLARR_PROCESS_NAME);

                _processProvider.Kill(processId);
            }
        }
    }
}
