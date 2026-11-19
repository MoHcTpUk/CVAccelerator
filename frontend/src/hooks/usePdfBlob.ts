import { useEffect, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { getPdf } from '../api/jobs'
import type { JobDto } from '../api/types'

/** Downloads the PDF of a succeeded job and exposes it as an object URL, revoked on job change and unmount. */
export function usePdfBlob(job: JobDto | undefined) {
  const pdfUrl = job?.status === 'Succeeded' ? job.pdfUrl : null
  const query = useQuery({
    queryKey: ['pdf', job?.id, pdfUrl],
    queryFn: ({ signal }) => getPdf(pdfUrl!, signal),
    enabled: pdfUrl !== null,
    staleTime: Infinity,
  })
  const blob = pdfUrl !== null ? query.data : undefined

  const [blobUrl, setBlobUrl] = useState<string | null>(null)
  useEffect(() => {
    // The object URL is an external resource tied to the blob: created here, revoked in cleanup.
    if (!blob) {
      // oxlint-disable-next-line react/set-state-in-effect
      setBlobUrl(null)
      return
    }
    const url = URL.createObjectURL(blob)
    // oxlint-disable-next-line react/set-state-in-effect
    setBlobUrl(url)
    return () => URL.revokeObjectURL(url)
  }, [blob])

  return { blob: blob ?? null, blobUrl, isLoading: pdfUrl !== null && query.isPending, error: pdfUrl !== null ? query.error : null }
}
