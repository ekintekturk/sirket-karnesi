import { useEffect, useRef, useState } from 'react';
import { api } from '../shared/api/client';
import { Icon } from '../shared/Icon';
import { strings } from '../shared/strings.tr';

type State = 'loading' | 'ready' | 'error';

const TIMEOUT_MS = 10_000;

/** Any answer other than "ready", and no answer in time, is the same error to the user. */
async function askStatus(signal: AbortSignal): Promise<State> {
  try {
    const { data } = await api.GET('/api/system/status', {
      signal: AbortSignal.any([signal, AbortSignal.timeout(TIMEOUT_MS)]),
    });
    return data?.status === 'ready' ? 'ready' : 'error';
  } catch {
    return 'error';
  }
}

export function SystemStatus() {
  const [state, setState] = useState<State>('loading');
  const [attempt, setAttempt] = useState(0);
  const heading = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    const leaving = new AbortController();
    void askStatus(leaving.signal).then((next) => {
      if (!leaving.signal.aborted) {
        setState(next);
      }
    });
    return () => leaving.abort();
  }, [attempt]);

  function retry() {
    setState('loading');
    setAttempt(attempt + 1);
    // The button is about to disappear; keep the keyboard user on the page.
    heading.current?.focus();
  }

  const text = strings.status;
  return (
    <>
      <div className="page-title">
        <h1 ref={heading} tabIndex={-1}>
          {strings.menu.scorecard}
        </h1>
        <p>{text[state].subtitle}</p>
      </div>
      {/* One lasting live region: a region that appears together with its text is often not read. */}
      <div role="status" className="status" hidden={state === 'error'}>
        {state === 'loading' && (
          <div className="panel panel-loading">
            <p>{text.loading.title}</p>
            <div className="bar bar-short" />
            <div className="bar bar-medium" />
            <div className="bar bar-block" />
          </div>
        )}
        {state === 'ready' && (
          <div className="panel panel-ready">
            <Icon size={48} path="M4 12l5 5L20 6" />
            <h2>{text.ready.title}</h2>
            <p>{text.ready.text}</p>
          </div>
        )}
      </div>
      {state === 'error' && (
        <div role="alert" className="panel panel-error">
          <Icon size={48} path="M12 3l10 18H2zM12 10v5M12 18v.5" />
          <h2>{text.error.title}</h2>
          <p>{text.error.text}</p>
          <button type="button" className="primary" onClick={retry}>
            {text.error.retry}
          </button>
        </div>
      )}
    </>
  );
}
