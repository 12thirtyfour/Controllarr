import { renderHook } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import usePrevious from './usePrevious';

describe('usePrevious', () => {
  it('returns undefined on initial render and the previous value after rerenders', () => {
    const { result, rerender } = renderHook(
      ({ value }) => usePrevious(value),
      { initialProps: { value: 'first' } }
    );

    expect(result.current).toBeUndefined();

    rerender({ value: 'second' });
    expect(result.current).toBe('first');

    rerender({ value: 'third' });
    expect(result.current).toBe('second');
  });
});
