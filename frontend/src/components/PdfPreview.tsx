export function PdfPreview({ blobUrl }: { blobUrl: string }) {
  return <iframe className="pdf-preview" title="Предпросмотр PDF" src={blobUrl} />
}
