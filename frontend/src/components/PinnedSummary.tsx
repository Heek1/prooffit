import { useEffect, useState, type RefObject } from 'react'
import type { RequirementMatch } from '../api.ts'
import { useLanguage } from '../i18n/language.ts'
import { countByStatus, weight } from '../report.ts'

/**
 * The verdict, kept in view on a phone once the report's own heading has scrolled away: the
 * list of requirements is long there, and the evidence for each sits under it. The desktop
 * keeps the evidence panel beside the list instead, so the bar is for narrow screens only.
 * It repeats the heading, so assistive technology is not told it twice.
 */
export function PinnedSummary({
  requirements,
  score,
  heading,
}: {
  requirements: RequirementMatch[]
  score: number
  heading: RefObject<HTMLElement | null>
}) {
  const shown = useScrolledPast(heading)
  const { t } = useLanguage()
  if (!shown) return null

  const { confirmed } = countByStatus(requirements)
  return (
    <div
      aria-hidden="true"
      data-testid="pinned-summary"
      className="fixed inset-x-0 top-0 z-20 border-b border-rule bg-sheet/95 px-4 py-2 shadow-paper backdrop-blur-sm lg:hidden print:hidden"
    >
      <div className="flex items-baseline justify-between gap-3 text-sm">
        <span className="font-medium tabular-nums">
          {t.report.pinned(confirmed, requirements.length)}
        </span>
        <span className="text-ink-soft tabular-nums">{t.report.pinnedScore(score)}</span>
      </div>
      <div className="mt-1.5 flex h-2 gap-0.5">
        {requirements.map((requirement) => (
          <span
            key={requirement.id}
            style={{ flexGrow: weight(requirement) }}
            className={`mark mark-${requirement.status} h-auto w-auto basis-0 border`}
          />
        ))}
      </div>
    </div>
  )
}

/** True once the element has gone above the top of the screen. */
function useScrolledPast(element: RefObject<HTMLElement | null>): boolean {
  const [past, setPast] = useState(false)

  useEffect(() => {
    const target = element.current
    if (!target || typeof IntersectionObserver === 'undefined') return
    const observer = new IntersectionObserver(([entry]) => {
      // Gone off the top, not merely below the fold at the bottom.
      setPast(!entry.isIntersecting && entry.boundingClientRect.top < 0)
    })
    observer.observe(target)
    return () => observer.disconnect()
  }, [element])

  return past
}
