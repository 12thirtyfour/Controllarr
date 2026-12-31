using Controllarr.Common.EnvironmentInfo;

namespace Controllarr.Common.Instrumentation
{
    public class InitializeLogger
    {
        private readonly IOsInfo _osInfo;

        public InitializeLogger(IOsInfo osInfo)
        {
            _osInfo = osInfo;
        }

        public void Initialize()
        {
            _ = _osInfo;
        }
    }
}
