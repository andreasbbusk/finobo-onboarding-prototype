import { Check } from 'lucide-react'

import * as m from '~/paraglide/messages.js'

const STEPS = [
  {
    title: m.onboarding_result_process_calculated_title,
    body: m.onboarding_result_process_calculated_body,
  },
  { title: m.onboarding_result_process_needs_title, body: m.onboarding_result_process_needs_body },
  {
    title: m.onboarding_result_process_threads_title,
    body: m.onboarding_result_process_threads_body,
  },
  { title: m.onboarding_result_process_banks_title, body: m.onboarding_result_process_banks_body },
  {
    title: m.onboarding_result_process_choice_title,
    body: m.onboarding_result_process_choice_body,
  },
]

/** The first step is done: our calculation. The rest are numbered, with a line joining the markers. */
export function ProcessSteps() {
  return (
    <section className="flex flex-col gap-6">
      <div className="flex flex-col gap-3">
        <h2 className="font-heading text-foreground max-w-[14ch] text-h3 lg:text-h2 text-balance font-semibold leading-8 tracking-tight lg:leading-10">
          {m.onboarding_result_process_title()}
        </h2>
        <p className="text-body text-ink-muted">{m.onboarding_result_process_duration()}</p>
      </div>
      <ol className="flex flex-col">
        {STEPS.map((step, index) => {
          const done = index === 0
          const last = index === STEPS.length - 1
          return (
            <li key={step.title()} className="flex gap-4">
              <div aria-hidden className="flex w-8 shrink-0 flex-col items-center">
                <span
                  className={`text-small flex size-8 shrink-0 items-center justify-center rounded-full font-bold ${done ? 'bg-sage text-white' : 'bg-rule text-foreground'}`}
                >
                  {done ? <Check className="size-4" strokeWidth={3} /> : index + 1}
                </span>
                {!last && <span className={`min-h-3 w-0.5 grow ${done ? 'bg-sage' : 'bg-rule'}`} />}
              </div>
              <div className={`flex flex-col gap-0.5 pt-1 ${last ? '' : 'pb-7'}`}>
                <h3 className="text-h5 text-foreground font-semibold leading-snug">
                  {step.title()}
                </h3>
                <p className="text-body text-ink-muted text-pretty">{step.body()}</p>
              </div>
            </li>
          )
        })}
      </ol>
    </section>
  )
}
