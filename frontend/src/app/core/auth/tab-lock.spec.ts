import { firstValueFrom, Observable, of, Subject, throwError } from 'rxjs';
import { oneTabAtATime } from './tab-lock';

type LockWork = () => Promise<unknown>;

describe('oneTabAtATime', () => {
  afterEach(() => {
    Reflect.deleteProperty(navigator, 'locks');
  });

  function useLocks(request: (name: string, options: LockOptions, work: LockWork) => unknown) {
    Object.defineProperty(navigator, 'locks', { configurable: true, value: { request } });
  }

  /** Two callers stand in for two tabs, because the lock belongs to the browser. */
  function useQueue(): void {
    let last: Promise<unknown> = Promise.resolve();

    useLocks((_name, _options, work) => {
      const turn = last.then(work);
      last = turn.catch(() => undefined);

      return turn;
    });
  }

  function recorded(started: string[], name: string, source: Observable<string>) {
    return new Observable<string>((subscriber) => {
      started.push(name);

      return source.subscribe(subscriber);
    });
  }

  it('starts the second only when the first has its answer', async () => {
    useQueue();
    const started: string[] = [];
    const answer = new Subject<string>();

    const first = firstValueFrom(oneTabAtATime('x', recorded(started, 'first', answer)));
    const second = firstValueFrom(oneTabAtATime('x', recorded(started, 'second', of('two'))));
    await new Promise((resolve) => setTimeout(resolve));
    expect(started).toEqual(['first']);

    answer.next('one');
    expect(await first).toBe('one');
    expect(await second).toBe('two');
    expect(started).toEqual(['first', 'second']);
  });

  it('passes a failure on, runs it once and lets the next one in', async () => {
    useQueue();
    const started: string[] = [];
    const failure = new Error('refused');

    const first = firstValueFrom(
      oneTabAtATime(
        'x',
        recorded(
          started,
          'first',
          throwError(() => failure),
        ),
      ),
    );
    const second = firstValueFrom(oneTabAtATime('x', recorded(started, 'second', of('two'))));

    await expect(first).rejects.toBe(failure);
    expect(await second).toBe('two');
    expect(started).toEqual(['first', 'second']);
  });

  it('continues without the lock when waiting for it is aborted', async () => {
    useLocks((_name, options) => {
      expect(options.signal).toBeInstanceOf(AbortSignal);

      return Promise.reject(new DOMException('waited too long', 'TimeoutError'));
    });

    expect(await firstValueFrom(oneTabAtATime('x', of('answer')))).toBe('answer');
  });

  it('runs directly in a browser without locks', () => {
    const answers: string[] = [];

    oneTabAtATime('x', of('answer')).subscribe((answer) => answers.push(answer));

    expect(answers).toEqual(['answer']);
  });
});
