import { useCallback, useEffect, useState } from 'react'

/** 进页面时读一次接口；reload 重新读，set 用接口返回的新数据直接替换。 */
export function useLoad<T>(load: () => Promise<T>, deps: unknown[]) {
  const [data, setData] = useState<T | null>(null)
  const [error, setError] = useState('')
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const run = useCallback(load, deps)
  const reload = useCallback(() => {
    run().then((d) => { setData(d); setError('') }, (e: Error) => setError(e.message))
  }, [run])
  useEffect(reload, [reload])
  return { data, error, reload, set: setData }
}
