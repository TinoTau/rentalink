// 把屏幕上的纸（#sheets 里的 .paper：4 页合同，或横放的登记簿）逐页画成图片，拼成 A4 的 PDF 下载。
// 屏幕预览时 .paper 按容器宽度缩放；截图时在副本里去掉缩放，按真实 A4 尺寸（794 × 1123 px）放大 2 倍画，打印清楚。
// 用到时才加载这两个库（体积较大）。

export async function downloadContractPdf(fileName: string, orientation: 'portrait' | 'landscape' = 'portrait'): Promise<void> {
  const [{ default: html2canvas }, { jsPDF }] = await Promise.all([import('html2canvas-pro'), import('jspdf')])
  const papers = [...document.querySelectorAll<HTMLElement>('#sheets .paper')]
  if (papers.length === 0) throw new Error('No contract pages to export')
  const pdf = new jsPDF({ unit: 'mm', format: 'a4', orientation, compress: true })
  const [w, h] = orientation === 'landscape' ? [297, 210] : [210, 297]
  for (const [n, paper] of papers.entries()) {
    const canvas = await html2canvas(paper, {
      scale: 2,
      backgroundColor: '#ffffff',
      useCORS: true,
      onclone: (doc) => {
        const copy = doc.querySelectorAll<HTMLElement>('#sheets .paper')[n]
        copy.style.transform = 'none'
        // 蓝字（预填内容）打印出来是黑字，和打印样式一致
        copy.querySelectorAll<HTMLElement>('.fl').forEach((el) => { el.style.color = '#000' })
        const wrap = copy.parentElement
        if (wrap) { wrap.style.height = 'auto'; wrap.style.overflow = 'visible' }
      },
    })
    if (n > 0) pdf.addPage()
    pdf.addImage(canvas.toDataURL('image/jpeg', 0.92), 'JPEG', 0, 0, w, h)
  }
  pdf.save(fileName)
}
