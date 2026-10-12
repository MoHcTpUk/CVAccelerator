interface Props {
  blobUrl: string
  fileName: string | null
}

/** The file name (`cv-<company>-<date>.pdf`) comes from the server. */
export function DownloadButton({ blobUrl, fileName }: Props) {
  return (
    <a className="button primary" href={blobUrl} download={fileName ?? 'cv.pdf'}>
      Скачать PDF
    </a>
  )
}
