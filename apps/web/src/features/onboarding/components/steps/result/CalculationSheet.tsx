import {
  buttonVariants,
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
  Drawer,
  DrawerClose,
  DrawerContent,
  DrawerDescription,
  DrawerHeader,
  DrawerTitle,
  DrawerTrigger,
} from '@finobo/ui'
import { CreditCard, House, X } from 'lucide-react'
import type { ReactNode } from 'react'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { debtTotal, type Loan } from '../../../lib/loans'
import type { HeroPurpose, OnboardingResult, ResultHero } from '../../../lib/result'
import { debtInMillions, kroner as formatKroner } from '../../../lib/result-copy'
import { useOnboardingStore } from '../../../onboarding.store'
import { loanFacts, loanName } from '../debt/loan-copy'

// Paper words the reason for renovation and a larger purchase only.
const EQUITY_FIRST: Partial<Record<HeroPurpose, () => string>> = {
  renovation: m.onboarding_result_calc_equity_first_renovation,
  purchase: m.onboarding_result_calc_equity_first_purchase,
}

const row = 'flex items-center justify-between gap-3 py-3'
const label = 'text-small text-foreground font-semibold'
const value = 'text-small text-foreground shrink-0 font-bold tabular-nums'
const linkTrigger = buttonVariants({ variant: 'link' })

const drawerPopup =
  'mx-auto flex h-auto max-h-[90dvh] max-w-xl flex-col self-end overflow-hidden rounded-t-2xl p-0 ease-[cubic-bezier(0.32,0.72,0,1)] [transform:translateY(var(--drawer-swipe-movement-y))] motion-safe:data-ending-style:[transform:translateY(100%)] motion-safe:data-starting-style:[transform:translateY(100%)]'

type BodyProps = { result: OnboardingResult; hero: ResultHero }

function Section({
  icon,
  title,
  source,
  children,
}: {
  icon: ReactNode
  title: string
  source?: string
  children: ReactNode
}) {
  return (
    <section className="flex flex-col gap-1">
      <h3 className="font-heading text-body text-foreground flex items-center gap-2 font-semibold">
        <span aria-hidden className="shrink-0">
          {icon}
        </span>
        <span className="grow">{title}</span>
        {source && <span className="text-xs text-ink-muted font-normal">{source}</span>}
      </h3>
      {children}
    </section>
  )
}

function CalculationBody({ result, hero, layout }: BodyProps & { layout: 'stack' | 'columns' }) {
  const home = useOnboardingStore((s) => s.home)
  const loans = useOnboardingStore((s) => s.loans)
  const locale = getLocale()
  const format = new Intl.NumberFormat(locale).format
  const kroner = (amount: number) => formatKroner(amount, locale)
  const percent = new Intl.NumberFormat(locale, {
    style: 'percent',
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  }).format
  const perMonth = (amount: number) =>
    m.onboarding_result_calc_per_month({ amount: format(amount) })
  const entered = loans.filter((loan) => loan.remainingDebt !== null)
  const adjusted =
    home !== null && home.property.estimatedValue !== home.lookupResult.estimatedValue
  const equityFirst =
    hero.kind === 'figure' && hero.primary.kind === 'equity'
      ? EQUITY_FIRST[hero.purpose]
      : undefined

  const loanRow = (loan: Loan) => {
    const [, ...facts] = loanFacts(loan, locale)
    return (
      <li
        key={loan.id}
        className="border-rule grid grid-cols-[1fr_auto] gap-x-3 gap-y-0.5 border-b py-3"
      >
        <span className="text-small text-foreground font-semibold first-letter:uppercase">
          {loanName(loan)}
        </span>
        <span className={value}>{kroner(loan.remainingDebt ?? 0)}</span>
        {facts.length > 0 && (
          <span className="text-xs text-ink-muted col-span-2 tabular-nums">
            {facts.join(' · ')}
          </span>
        )}
      </li>
    )
  }

  const homeSection = home && home.property.estimatedValue !== null && (
    <Section
      icon={<House size={18} />}
      title={m.onboarding_result_calc_home_title()}
      source={
        adjusted
          ? m.onboarding_result_calc_home_adjusted()
          : m.onboarding_result_calc_home_looked_up()
      }
    >
      <div className="flex items-start justify-between gap-3 py-3">
        <span className="ph-no-capture flex min-w-0 flex-col gap-0.5 wrap-break-word">
          <span className={label}>{home.property.address}</span>
          <span className="text-xs text-ink-muted">
            {(adjusted
              ? m.onboarding_result_calc_home_value_adjusted
              : m.onboarding_result_calc_home_value_looked_up)({
              place: `${home.property.zipCode} ${home.property.city}`,
            })}
          </span>
        </span>
        <span className={value}>{kroner(home.property.estimatedValue)}</span>
      </div>
    </Section>
  )

  const loansSection = (
    <Section
      icon={<CreditCard size={18} />}
      title={m.onboarding_result_calc_loans_title()}
      source={m.onboarding_result_calc_from_you()}
    >
      <ul>{entered.map(loanRow)}</ul>
      <p className={`${row} pb-0`}>
        <span className="text-small text-ink-muted font-semibold">
          {m.onboarding_result_calc_total()}
        </span>
        <span className={value}>{debtInMillions(debtTotal(entered).sum, locale)}</span>
      </p>
    </Section>
  )

  const resultSection = (
    <section className="bg-muted flex flex-col gap-1 rounded-2xl p-4">
      <h3 className="font-heading text-body text-foreground font-semibold">
        {m.onboarding_result_calc_result_title()}
      </h3>
      <dl className="divide-rule divide-y">
        <div className={row}>
          <dt className={label}>{m.onboarding_result_calc_payment_today()}</dt>
          <dd className="text-small text-ink-muted shrink-0 tabular-nums">
            {perMonth(result.today.monthlyPayment)}
          </dd>
        </div>
        <div className={row}>
          <dt className={label}>{m.onboarding_result_calc_payment_new()}</dt>
          <dd className={value}>{perMonth(result.proposed.monthlyPayment)}</dd>
        </div>
        <div className={row}>
          <dt className={label}>{m.onboarding_result_calc_loan_to_value()}</dt>
          <dd className={value}>{percent(result.loanToValue)}</dd>
        </div>
        {result.equity.level !== 'none' && (
          <div className={row}>
            <dt className={label}>{m.onboarding_result_calc_equity()}</dt>
            <dd className={value}>{kroner(result.equity.amount)}</dd>
          </div>
        )}
      </dl>
      {equityFirst && (
        <p className="text-small text-foreground text-pretty pt-3">{equityFirst()}</p>
      )}
      <p className="text-xs text-ink-muted text-pretty pt-1">
        {m.onboarding_result_calc_estimate()}
      </p>
    </section>
  )

  if (layout === 'columns') {
    return (
      <div className="grid grid-cols-2 items-start gap-7">
        <div className="flex flex-col gap-7">
          {homeSection}
          {loansSection}
        </div>
        {resultSection}
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-7">
      {homeSection}
      {loansSection}
      {resultSection}
    </div>
  )
}

function CalculationDrawer(props: BodyProps) {
  return (
    <div className="lg:hidden">
      <Drawer swipeDirection="down">
        <DrawerTrigger className={linkTrigger}>{m.onboarding_result_calc_link()}</DrawerTrigger>
        <DrawerContent showClose={false} className={drawerPopup}>
          <DrawerHeader className="border-rule mb-0 shrink-0 gap-3 border-b px-5 pt-5 pb-4">
            <div className="flex items-start justify-between gap-3">
              <div className="flex min-w-0 flex-col gap-1">
                <DrawerTitle className="text-h4 font-bold tracking-tight">
                  {m.onboarding_result_calc_title()}
                </DrawerTitle>
                <DrawerDescription className="text-small text-ink-muted text-pretty">
                  {m.onboarding_result_calc_intro()}
                </DrawerDescription>
              </div>
              <DrawerClose
                aria-label={m.onboarding_result_calc_close()}
                className="text-foreground focus-visible:ring-ring -mt-2 -mr-2 flex size-11 shrink-0 cursor-pointer items-center justify-center rounded-full transition-transform duration-150 ease-out focus-visible:ring-2 focus-visible:ring-offset-2 focus-visible:outline-none active:scale-[0.97]"
              >
                <X aria-hidden className="size-4" strokeWidth={2.4} />
              </DrawerClose>
            </div>
          </DrawerHeader>
          <div className="min-h-0 overflow-y-auto overscroll-contain px-5 pt-5 pb-7">
            <CalculationBody {...props} layout="stack" />
          </div>
        </DrawerContent>
      </Drawer>
    </div>
  )
}

function CalculationDialog(props: BodyProps) {
  return (
    <div className="hidden lg:block">
      <Dialog>
        <DialogTrigger className={linkTrigger}>{m.onboarding_result_calc_link()}</DialogTrigger>
        <DialogContent
          closeLabel={m.onboarding_result_calc_close()}
          // The popup fits its content, so a tall one needs a cap to scroll inside the viewport.
          className="max-h-[calc(100dvh-4rem)] max-w-236 overflow-y-auto p-0"
        >
          <DialogHeader className="border-rule mb-0 gap-1 border-b pt-5 pr-14 pb-4 pl-5">
            <DialogTitle className="text-h4 font-bold tracking-tight">
              {m.onboarding_result_calc_title()}
            </DialogTitle>
            <DialogDescription className="text-small text-ink-muted text-pretty">
              {m.onboarding_result_calc_intro()}
            </DialogDescription>
          </DialogHeader>
          <div className="px-5 pt-5 pb-7">
            <CalculationBody {...props} layout="columns" />
          </div>
        </DialogContent>
      </Dialog>
    </div>
  )
}

export function CalculationSheet(props: BodyProps) {
  return (
    <>
      {/* shortcut: crossing lg while open keeps the open shell and loses focus on close; move to one root if it is reported. */}
      <CalculationDrawer {...props} />
      <CalculationDialog {...props} />
    </>
  )
}
