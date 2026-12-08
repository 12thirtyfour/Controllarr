import React, { useEffect, useMemo, useState } from 'react';
import { useUiSettingsValues } from 'Settings/UI/useUiSettings';
import { parseDate } from 'Utilities/Date/dateUtils';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';

interface StartTimeProps {
  startTime: string;
}

function StartTime(props: StartTimeProps) {
  const { startTime } = props;
  const { timeFormat, longDateFormat } = useUiSettingsValues();
  const [time, setTime] = useState(Date.now());

  const { formattedStartTime, uptime } = useMemo(() => {
    const startMs = parseDate(startTime)?.getTime() ?? 0;
    const nowMs = parseDate(time)?.getTime() ?? Date.now();

    return {
      uptime: formatTimeSpan(Math.max(0, nowMs - startMs)),
      formattedStartTime: formatDateTime(
        startTime,
        longDateFormat,
        timeFormat,
        {
          includeSeconds: true,
        }
      ),
    };
  }, [startTime, time, longDateFormat, timeFormat]);

  useEffect(() => {
    const interval = setInterval(() => setTime(Date.now()), 1000);

    return () => {
      clearInterval(interval);
    };
  }, [setTime]);

  return <span title={formattedStartTime}>{uptime}</span>;
}

export default StartTime;
