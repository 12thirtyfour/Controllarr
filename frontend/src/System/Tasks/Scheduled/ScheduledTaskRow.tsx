import React, { useCallback, useEffect, useMemo, useState } from 'react';
import {
  useCancelCommand,
  useCommand,
  useExecuteCommand,
} from 'Commands/useCommands';
import IconButton from 'Components/Link/IconButton';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import TableRow from 'Components/Table/TableRow';
import useModalOpenState from 'Helpers/Hooks/useModalOpenState';
import { icons, kinds } from 'Helpers/Props';
import { useUiSettingsValues } from 'Settings/UI/useUiSettings';
import { isCommandExecuting } from 'Utilities/Command';
import { formatRelativeFromNow, parseDate } from 'Utilities/Date/dateUtils';
import formatDate from 'Utilities/Date/formatDate';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatShortTimeSpan from 'Utilities/Date/formatShortTimeSpan';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';
import translate from 'Utilities/String/translate';
import styles from './ScheduledTaskRow.module.css';

interface ScheduledTaskRowProps {
  id: number;
  taskName: string;
  name: string;
  interval: number;
  lastExecution: string;
  lastStartTime: string;
  lastDuration: string;
  nextExecution: string;
}

function ScheduledTaskRow({
  taskName,
  name,
  interval,
  lastExecution,
  lastStartTime,
  lastDuration,
  nextExecution,
}: ScheduledTaskRowProps) {
  const executeCommand = useExecuteCommand();
  const { showRelativeDates, longDateFormat, shortDateFormat, timeFormat } =
    useUiSettingsValues();
  const command = useCommand(taskName);
  const { cancelCommand } = useCancelCommand(command?.id ?? 0);

  const [time, setTime] = useState(Date.now());
  const [
    isCancelConfirmModalOpen,
    openCancelConfirmModal,
    closeCancelConfirmModal,
  ] = useModalOpenState(false);

  const isQueued = !!(command && command.status === 'queued');
  const isExecuting = isCommandExecuting(command);
  const isCancellable = !!(
    command &&
    (command.status === 'queued' || command.status === 'started')
  );
  const isDisabled = interval === 0;
  const nextExecDate = parseDate(nextExecution);
  const executeNow =
    !isDisabled && !!nextExecDate && Date.now() > nextExecDate.getTime();
  const hasNextExecutionTime = !isDisabled && !executeNow;
  const lastStartDate = parseDate(lastStartTime);
  const minEpoch = parseDate('2010-01-01')!.getTime();
  const hasLastStartTime =
    !!lastStartDate && lastStartDate.getTime() > minEpoch;

  const duration = useMemo(() => {
    return formatShortTimeSpan(interval * 60 * 1000);
  }, [interval]);

  const { lastExecutionTime, nextExecutionTime } = useMemo(() => {
    const isDisabled = interval === 0;

    if (showRelativeDates && time) {
      return {
        lastExecutionTime: formatRelativeFromNow(lastExecution),
        nextExecutionTime: isDisabled
          ? '-'
          : formatRelativeFromNow(nextExecution),
      };
    }

    return {
      lastExecutionTime: formatDate(lastExecution, shortDateFormat),
      nextExecutionTime: isDisabled
        ? '-'
        : formatDate(nextExecution, shortDateFormat),
    };
  }, [
    time,
    interval,
    lastExecution,
    nextExecution,
    showRelativeDates,
    shortDateFormat,
  ]);

  const handleExecutePress = useCallback(() => {
    executeCommand({ name: taskName });
  }, [taskName, executeCommand]);

  const handleCancelPress = useCallback(() => {
    cancelCommand();
    closeCancelConfirmModal();
  }, [cancelCommand, closeCancelConfirmModal]);

  useEffect(() => {
    const interval = setInterval(() => setTime(Date.now()), 1000);

    return () => {
      clearInterval(interval);
    };
  }, [setTime]);

  return (
    <TableRow>
      <TableRowCell>{name}</TableRowCell>
      <TableRowCell className={styles.interval}>
        {isDisabled ? 'disabled' : duration}
      </TableRowCell>

      <TableRowCell
        className={styles.lastExecution}
        title={formatDateTime(lastExecution, longDateFormat, timeFormat)}
      >
        {lastExecutionTime}
      </TableRowCell>

      {hasLastStartTime ? (
        <TableRowCell className={styles.lastDuration} title={lastDuration}>
          {formatTimeSpan(lastDuration)}
        </TableRowCell>
      ) : (
        <TableRowCell className={styles.lastDuration}>-</TableRowCell>
      )}

      {isDisabled ? (
        <TableRowCell className={styles.nextExecution}>-</TableRowCell>
      ) : null}

      {executeNow && isQueued ? (
        <TableRowCell className={styles.nextExecution}>queued</TableRowCell>
      ) : null}

      {executeNow && !isQueued ? (
        <TableRowCell className={styles.nextExecution}>now</TableRowCell>
      ) : null}

      {hasNextExecutionTime ? (
        <TableRowCell
          className={styles.nextExecution}
          title={formatDateTime(nextExecution, longDateFormat, timeFormat, {
            includeSeconds: true,
          })}
        >
          {nextExecutionTime}
        </TableRowCell>
      ) : null}

      <TableRowCell className={styles.actions}>
        {isCancellable && (
          <IconButton
            title={translate('Cancel')}
            aria-label={translate('Cancel')}
            name={icons.REMOVE}
            onPress={openCancelConfirmModal}
          />
        )}

        <SpinnerIconButton
          name={icons.REFRESH}
          spinningName={icons.REFRESH}
          aria-label={translate('Run')}
          isSpinning={isExecuting}
          onPress={handleExecutePress}
        />
      </TableRowCell>

      <ConfirmModal
        isOpen={isCancelConfirmModalOpen}
        kind={kinds.DANGER}
        title={translate('Cancel')}
        message={
          command?.status === 'started'
            ? 'Are you sure you want to cancel this running task?'
            : translate('CancelPendingTask')
        }
        confirmLabel={translate('YesCancel')}
        cancelLabel={translate('NoLeaveIt')}
        onConfirm={handleCancelPress}
        onCancel={closeCancelConfirmModal}
      />
    </TableRow>
  );
}

export default ScheduledTaskRow;
