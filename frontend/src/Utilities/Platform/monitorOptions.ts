import { SeriesMonitor } from 'Platform/Platform';

interface MonitorOption {
  key: SeriesMonitor;
  value: string;
}

const monitorOptions: MonitorOption[] = [
  {
    key: 'allRetail',
    value: 'All Retail',
  },
  {
    key: 'all',
    value: 'All ROMs',
  },
  {
    key: 'defaultRegion',
    value: 'Default Region',
  },
  {
    key: 'missing',
    value: 'Missing',
  },
  {
    key: 'none',
    value: 'None',
  },
  {
    key: 'nonRetail',
    value: 'Non-Retail',
  },
];

export default monitorOptions;
