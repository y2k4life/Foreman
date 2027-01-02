"use client"

import * as React from "react"
import { zodResolver } from "@hookform/resolvers/zod"
import Link from "next/link"
import { ChevronRightIcon, RotateCcwIcon, Volume2Icon } from "lucide-react"
import { Controller, useForm, useWatch, type UseFormReturn } from "react-hook-form"

import { Section } from "@/components/dashboard-shell"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Slider } from "@/components/ui/slider"
import { Switch } from "@/components/ui/switch"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { useAlertsState } from "@/hooks/use-alerts"
import { postModSettings, useGameInfo, useModSettings, useVitals } from "@/hooks/use-coi"
import { areaTitle } from "@/lib/coi/alerts"
import { fmtSpeed } from "@/lib/coi/format"
import { fmtGameTime, fmtRealTime, gameMonthsIn, realSecondsOf } from "@/lib/coi/game-time"
import {
  changedSettings,
  DEFAULT_SAVE_SETTINGS,
  hasSetting,
  limitsOf,
  mutedList,
  saveSettingsOf,
  saveSettingsSchema,
  withMuted,
  type FlagSettingName,
  type NumberSettingName,
  type SaveSettingName,
  type SaveSettings,
} from "@/lib/coi/mod-settings"
import { levelWith, presetOf, PRESETS, type PresetName } from "@/lib/coi/settings-presets"
import type { ModSetting, VitalsRow } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

/** The short name of each setting on this page. */
const LABELS: Record<SaveSettingName, string> = {
  yellowMinutes: "Watch (yellow) when it runs out within",
  redMinutes: "Critical (red) when it runs out within",
  alertsEnabled: "Alerts for this save",
  redPopup: "Pop-up",
  redSound: "Sound",
  volumePercent: "Volume",
  redNotification: "Windows notification",
  yellowPopup: "Pop-up when a row turns Watch (yellow)",
  speedPopup: "Pop-up when the game speed changes a level",
  recoveredPopup: "Pop-up when a row is back to normal",
  gameAlertSound: "Sound on the game's own critical notifications",
  quietWhenPaused: "Quiet while the game is paused",
  repeatMinutes: "Same row alerts again after",
  recoverMinutes: "Back to normal after",
  mutedRows: "Muted rows",
}

/**
 * One short line under each setting: what it does, nothing more. The why (play minutes, the hold after a fix) is in
 * "How alerts work" at the bottom; the game's Mods window keeps the long description from config.json.
 */
const HINTS: Record<SaveSettingName, string> = {
  yellowMinutes: "A heads-up on Vitals and the bell. No sound.",
  redMinutes: "The loud alert. Keep it below Watch.",
  alertsEnabled: "Off: no pop-ups, sounds or notifications. The rows still change colour.",
  redPopup: "Stays in the lower right until you close it.",
  redSound: "Two short tones.",
  volumePercent: "Let go of the slider to hear it.",
  redNotification: "Seen even when the game is in front.",
  yellowPopup: "A short pop-up that closes by itself.",
  speedPopup: "When a row changes only because you changed the game speed.",
  recoveredPopup: "When a Watch or Critical row is OK again.",
  gameAlertSound: "The same tones for the game's own critical notifications.",
  quietWhenPaused: "Nothing pops up or sounds during a pause.",
  repeatMinutes: "After an alert, the same row stays quiet this long.",
  recoverMinutes: "How long a row must stay better to count as OK again.",
  mutedRows: "Rows that never alert. Mute a row from its alert controls on Vitals.",
}

/** What a preset changes, in the order the player reads it. */
const PRESET_FACTS = (name: PresetName) => {
  const v = PRESETS[name].values
  return `Watch ${v.yellowMinutes} min · Critical ${v.redMinutes} min · same row again after ${v.repeatMinutes} min`
}

type SettingsForm = UseFormReturn<SaveSettings>

/**
 * The Settings page: every alert setting, kept in the game's save (Foreman's mod settings) and saved with one button,
 * each with what it does; plus what this browser allows (sound, notifications), which is not a setting.
 */
export function AlertSettings() {
  const { data, error } = useModSettings()
  const vitals = useVitals()
  const settings = data?.settings
  const current = React.useMemo(() => saveSettingsOf(settings), [settings])
  const schema = React.useMemo(() => saveSettingsSchema(settings ?? []), [settings])
  const form = useForm<SaveSettings>({ resolver: zodResolver(schema), values: current, resetOptions: { keepDirtyValues: true }, mode: "onChange" })
  const watched = { ...current, ...(useWatch({ control: form.control }) as Partial<SaveSettings>) }
  const changed = changedSettings(current, watched)
  const changes = Object.keys(changed).length
  const [status, setStatus] = React.useState<{ ok: boolean; text: string } | null>(null)

  const submit = form.handleSubmit(async (values) => {
    const send = changedSettings(current, values)
    if (Object.keys(send).length === 0) {
      return
    }

    try {
      await postModSettings(send)
      setStatus({ ok: true, text: "Saved in the game's save." })
    } catch (e) {
      setStatus({ ok: false, text: e instanceof Error ? e.message : "The game refused the change." })
    }
  })

  const note = vitals.data?.settings?.note
  const speed = gameSpeedOf(vitals.data)
  const off = watched.alertsEnabled === false

  return (
    <Section>
      <form
        noValidate
        onSubmit={(e) => {
          setStatus(null)
          void submit(e)
        }}
        className="grid gap-4 @3xl/main:grid-cols-2"
      >
        {!data && error && (
          <Card className="@3xl/main:col-span-2">
            <CardContent className="text-sm text-muted-foreground">
              {error.offline
                ? "Waiting for the game: the settings are read from the save."
                : "This version of the mod has no settings: the defaults apply (Watch 60, Critical 30 real minutes)."}
            </CardContent>
          </Card>
        )}

        <Presets form={form} watched={watched} />
        <LiveExample rows={vitals.data?.rows} yellowMinutes={watched.yellowMinutes} redMinutes={watched.redMinutes} saved={current} off={off} speed={speed} />

        <Card>
          <CardHeader>
            <CardTitle>When should I be warned?</CardTitle>
            <CardDescription>In real minutes before a row runs out, at the speed the game runs.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-5">
            <NumberField form={form} settings={settings} name="yellowMinutes" unit="real min" speed={speed} />
            <NumberField form={form} settings={settings} name="redMinutes" unit="real min" speed={speed} />
            <FlagField form={form} settings={settings} name="alertsEnabled" />
            <MutedRows form={form} settings={settings} />
            {note && <p className="text-sm text-muted-foreground">Note: {note}.</p>}
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>How should Critical reach me?</CardTitle>
            <CardDescription>When a row runs out within {watched.redMinutes} real minutes, or is failing now.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-5">
            <FlagField form={form} settings={settings} name="redPopup" disabled={off} />
            <FlagField form={form} settings={settings} name="redSound" disabled={off} />
            <VolumeField form={form} settings={settings} disabled={off || !watched.redSound} />
            <FlagField form={form} settings={settings} name="redNotification" disabled={off} />
            <FlagField form={form} settings={settings} name="gameAlertSound" disabled={off} />
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>What else should pop up?</CardTitle>
            <CardDescription>Smaller news. Each one is also in the bell&apos;s list, pop-up or not.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-5">
            <FlagField form={form} settings={settings} name="yellowPopup" disabled={off} />
            <FlagField form={form} settings={settings} name="speedPopup" disabled={off} />
            <FlagField form={form} settings={settings} name="recoveredPopup" disabled={off} />
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>How often?</CardTitle>
            <CardDescription>In play minutes: paused time does not count.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-5">
            <NumberField form={form} settings={settings} name="repeatMinutes" unit="play min" disabled={off} />
            <NumberField form={form} settings={settings} name="recoverMinutes" unit="play min" disabled={off} />
            <FlagField form={form} settings={settings} name="quietWhenPaused" disabled={off} />
          </CardContent>
        </Card>

        <BrowserCard />
        <HowAlertsWork repeatMinutes={watched.repeatMinutes} recoverMinutes={watched.recoverMinutes} />

        <div className="sticky bottom-4 z-10 @3xl/main:col-span-2">
          <Card className="py-3 shadow-lg">
            <CardContent className="flex flex-wrap items-center gap-2">
              <Button type="submit" size="sm" disabled={changes === 0 || form.formState.isSubmitting || !data}>
                Save
              </Button>
              <Button type="button" size="sm" variant="outline" disabled={changes === 0} onClick={() => form.reset(current)}>
                Undo
              </Button>
              <Button type="button" size="sm" variant="ghost" onClick={() => form.reset(DEFAULT_SAVE_SETTINGS, { keepDefaultValues: true })}>
                <RotateCcwIcon />
                Defaults
              </Button>
              <p role="status" className={`text-sm ${status && !status.ok ? "text-destructive" : "text-muted-foreground"}`}>
                {changes > 0
                  ? `${changes} unsaved ${changes === 1 ? "change" : "changes"}: press Save to keep ${changes === 1 ? "it" : "them"}.`
                  : (status?.text ?? "All settings are saved in the game's save.")}
              </p>
            </CardContent>
          </Card>
        </div>
      </form>
    </Section>
  )
}

/** How alerts work, folded at the bottom: the why behind the settings for whoever wants it, not a wall to read first. */
function HowAlertsWork({ repeatMinutes, recoverMinutes }: { repeatMinutes: number; recoverMinutes: number }) {
  return (
    <Card className="py-0 @3xl/main:col-span-2">
      <details className="group">
        <summary className="flex cursor-pointer list-none items-center gap-2 px-6 py-4 font-medium [&::-webkit-details-marker]:hidden">
          <ChevronRightIcon className="size-4 transition-transform group-open:rotate-90" aria-hidden />
          How alerts work
        </summary>
      <CardContent className="pb-6 text-sm">
        <ul className="flex list-disc flex-col gap-1.5 pl-5">
          <li>
            Foreman watches the rows on the Vitals page every few seconds: power, maintenance, fuel, workers, food, health, Unity, housing, needs
            and waste.
          </li>
          <li>
            How a row gets its level (real minutes, the speed, the hold after a fix) is on the Vitals page, under{" "}
            <Link href="/vitals" className="font-medium underline underline-offset-4">
              How to read this
            </Link>
            .
          </li>
          <li>
            <strong>Watch (yellow)</strong>: a heads-up on the Vitals page, the bell and the tab title. <strong>Critical (red)</strong>: the loud
            alert, with a pop-up, sound and a Windows notification.
          </li>
          <li>
            <strong>How often</strong> keeps it from nagging. After a row alerts, that same row stays quiet for {repeatMinutes} play{" "}
            {repeatMinutes === 1 ? "minute" : "minutes"} even if it goes up and down; other rows can still alert. When a row gets better, it has
            to stay better for {recoverMinutes} play {recoverMinutes === 1 ? "minute" : "minutes"} before you are told it is back to normal, so a
            row right on the edge does not flip back and forth.
          </li>
          <li>
            <strong>Play minutes</strong> count only time with the game running: paused time does not count, so a quiet time does not run out
            while you are paused. With &quot;Quiet while the game is paused&quot; on, nothing alerts during a pause; Foreman still follows the rows,
            so you are not flooded when you unpause.
          </li>
          <li>
            Every setting here is kept in the game&apos;s save and changes only when you press <strong>Save</strong>. They are the same in every
            browser and for the Foreman Advisor. A new game starts from the defaults; the gear on Foreman&apos;s tile in the game&apos;s Mods window
            shows them too when you start one.
          </li>
        </ul>
      </CardContent>
      </details>
    </Card>
  )
}

type FieldProps<Name> = { form: SettingsForm; settings: ModSetting[] | undefined; name: Name; disabled?: boolean }

/** A setting's one line; and a note when this version of the mod does not have it. */
function Help({ settings, name, id }: { settings: ModSetting[] | undefined; name: SaveSettingName; id: string }) {
  const missing = settings != null && !settings.some((s) => s.name === name)
  return (
    <p id={id} className="text-xs text-muted-foreground">
      {missing ? "Needs a newer Foreman mod: not in this one." : HINTS[name]}
    </p>
  )
}

function FlagField({ form, settings, name, disabled }: FieldProps<FlagSettingName>) {
  const id = `setting-${name}`
  const missing = settings != null && !hasSetting(settings, name)
  return (
    <Controller
      control={form.control}
      name={name}
      render={({ field }) => (
        <div className="flex flex-col gap-1">
          <div className="flex items-center justify-between gap-3">
            <Label htmlFor={id}>{LABELS[name]}</Label>
            <Switch id={id} checked={field.value} onCheckedChange={field.onChange} disabled={disabled || missing} aria-describedby={`${id}-help`} />
          </div>
          <Help settings={settings} name={name} id={`${id}-help`} />
        </div>
      )}
    />
  )
}

function NumberField({ form, settings, name, unit, disabled, speed }: FieldProps<NumberSettingName> & { unit: string; speed?: GameSpeed }) {
  const minutes = useWatch({ control: form.control, name })
  const id = `setting-${name}`
  const error = form.formState.errors[name]?.message
  const { min, max } = limitsOf(settings, name)
  const missing = settings != null && !hasSetting(settings, name)
  return (
    <div className="flex flex-col gap-1">
      <div className="flex items-center justify-between gap-3">
        <Label htmlFor={id}>{LABELS[name]}</Label>
        <div className="flex shrink-0 items-center gap-2">
          <Input
            id={id}
            type="number"
            inputMode="numeric"
            min={min}
            max={max}
            className="w-20 text-right tabular-nums"
            disabled={disabled || missing}
            aria-invalid={!!error}
            aria-describedby={`${id}-help`}
            {...form.register(name, { valueAsNumber: true, deps: name === "yellowMinutes" ? ["redMinutes"] : undefined })}
          />
          <span className="w-16 text-sm text-muted-foreground">{unit}</span>
        </div>
      </div>
      {error && <p className="text-right text-xs text-destructive">{error}</p>}
      {speed && !error && Number.isFinite(minutes) && <GameTimeLine minutes={minutes} speed={speed} />}
      <Help settings={settings} name={name} id={`${id}-help`} />
    </div>
  )
}

function VolumeField({ form, settings, disabled }: Omit<FieldProps<"volumePercent">, "name">) {
  const alerts = useAlertsState()
  const missing = settings != null && !hasSetting(settings, "volumePercent")
  return (
    <Controller
      control={form.control}
      name="volumePercent"
      render={({ field }) => (
        <div className="flex flex-col gap-1 pl-4">
          <div className="flex items-center gap-3">
            <Label className="w-16">{LABELS.volumePercent}</Label>
            <Slider
              value={[field.value]}
              min={0}
              max={100}
              step={5}
              disabled={disabled || missing}
              onValueChange={([value]) => field.onChange(value)}
              onValueCommit={([value]) => alerts.playSound(value / 100)}
              aria-label="Volume"
              aria-describedby="setting-volumePercent-help"
            />
            <span className="w-12 shrink-0 whitespace-nowrap text-right text-sm tabular-nums text-muted-foreground">{field.value} %</span>
          </div>
          <Help settings={settings} name="volumePercent" id="setting-volumePercent-help" />
        </div>
      )}
    />
  )
}

/** The muted rows, unmuted here (saved with Save); rows are muted from the Vitals page. */
function MutedRows({ form, settings }: Omit<FieldProps<"mutedRows">, "name">) {
  return (
    <Controller
      control={form.control}
      name="mutedRows"
      render={({ field }) => {
        const muted = mutedList(field.value)
        return (
          <div className="flex flex-col gap-2">
            <Label>{LABELS.mutedRows}</Label>
            {muted.length === 0 ? (
              <p className="text-sm text-muted-foreground">None.</p>
            ) : (
              <div className="flex flex-wrap gap-2">
                {muted.map((area) => (
                  <Button key={area} type="button" variant="outline" size="sm" onClick={() => field.onChange(withMuted(field.value, area, false))}>
                    {areaTitle(area)}: unmute
                  </Button>
                ))}
              </div>
            )}
            <Help settings={settings} name="mutedRows" id="setting-mutedRows-help" />
          </div>
        )
      }}
    />
  )
}

/** What this browser allows. Not settings: the browser decides, per page load (sound) or once (notifications). */
function BrowserCard() {
  const alerts = useAlertsState()
  const { mock } = useGameInfo()
  const needsClick = !alerts.soundReady || alerts.permission === "default"
  return (
    <Card className="@3xl/main:col-span-2">
      <CardHeader>
        <CardTitle>This browser</CardTitle>
        <CardDescription>What the browser allows. Sound needs one click on the dashboard each time it loads; notifications need one allow.</CardDescription>
      </CardHeader>
      <CardContent className="flex flex-col gap-2 text-sm">
        <StatusLine label="Sound" value={alerts.soundReady ? "On for this page" : "Needs a click"} />
        <StatusLine label="Notifications" value={permissionText(alerts.permission)} />
        <StatusLine label="This tab" value={alerts.speaking ? "Plays the sound" : "Another tab plays the sound"} />
        <div className="mt-2 flex flex-wrap gap-2">
          {needsClick && (
            <Button type="button" size="sm" onClick={() => void alerts.enable()}>
              <Volume2Icon />
              Turn on sound and notifications
            </Button>
          )}
          <Button type="button" size="sm" variant="outline" onClick={alerts.test}>
            Test
          </Button>
          <Button type="button" size="sm" variant="outline" onClick={alerts.startOver}>
            Start over
          </Button>
          {mock && (
            <Button type="button" size="sm" variant="outline" onClick={alerts.fillDemo}>
              Fill the bell (demo)
            </Button>
          )}
        </div>
        <p className="text-xs text-muted-foreground">
          Test: the sound and a notification now. Start over: empties the bell and forgets what already alerted. No Windows notification? Check
          Windows notifications for the browser, and Focus (Do not disturb).
        </p>
      </CardContent>
    </Card>
  )
}

function StatusLine({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex items-center justify-between gap-2">
      <span>{label}</span>
      <Badge variant="outline">{value}</Badge>
    </div>
  )
}

function permissionText(permission: string): string {
  switch (permission) {
    case "granted":
      return "Allowed"
    case "denied":
      return "Blocked in the browser"
    case "default":
      return "Needs a click"
    default:
      return "Not available"
  }
}

/**
 * "How much do you want to hear?": three presets, so most players never touch a number. A preset sets when to warn,
 * what pops up and how often; volume, muted rows and the on/off switches stay the player's. Custom shows by itself
 * once a number is changed by hand.
 */
function Presets({ form, watched }: { form: SettingsForm; watched: SaveSettings }) {
  const current = presetOf(watched)
  const apply = (name: PresetName) => {
    for (const [key, value] of Object.entries(PRESETS[name].values)) {
      form.setValue(key as keyof SaveSettings, value as never, { shouldDirty: true, shouldValidate: true })
    }
  }
  return (
    <Card className="@3xl/main:col-span-2">
      <CardHeader>
        <CardTitle>How much do you want to hear?</CardTitle>
        <CardDescription>Pick one; the settings below follow. Change any of them and it becomes Custom.</CardDescription>
      </CardHeader>
      <CardContent>
        <div role="radiogroup" aria-label="Alert preset" className="grid gap-3 sm:grid-cols-4">
          {(Object.keys(PRESETS) as PresetName[]).map((name) => (
            <button
              key={name}
              type="button"
              role="radio"
              aria-checked={current === name}
              onClick={() => apply(name)}
              className={cn(
                "flex flex-col gap-1 rounded-lg border p-3 text-left outline-none hover:bg-muted/60 focus-visible:ring-2 focus-visible:ring-ring",
                current === name && "border-foreground bg-muted",
              )}
            >
              <span className="font-medium">{PRESETS[name].label}</span>
              <span className="text-sm text-muted-foreground">{PRESETS[name].line}</span>
              <span className="text-xs text-muted-foreground tabular-nums">{PRESET_FACTS(name)}</span>
            </button>
          ))}
          <div
            role="radio"
            aria-checked={current === undefined}
            aria-disabled
            className={cn("flex flex-col gap-1 rounded-lg border border-dashed p-3", current === undefined ? "border-foreground bg-muted" : "text-muted-foreground")}
          >
            <span className="font-medium">Custom</span>
            <span className="text-sm text-muted-foreground">Your own numbers, set below.</span>
          </div>
        </div>
      </CardContent>
    </Card>
  )
}

const LEVEL_WORD = { watch: "Watch", critical: "Critical" } as const
const LEVEL_DOT = { watch: "bg-status-warning", critical: "bg-status-critical" } as const

/**
 * The settings tried on the game as it is now, before Save: each Vitals row that would be Watch or Critical with its
 * minutes left, and a timeline of one stock running down with these two lines on it.
 */
function LiveExample({
  rows,
  yellowMinutes,
  redMinutes,
  saved,
  off,
  speed,
}: {
  rows: VitalsRow[] | undefined
  yellowMinutes: number
  redMinutes: number
  saved: SaveSettings
  off: boolean
  speed: GameSpeed | undefined
}) {
  const valid = Number.isFinite(yellowMinutes) && Number.isFinite(redMinutes)
  // Each row with these numbers and with the saved ones, so a row the new numbers take off the list still shows, greyed.
  const shown = (rows ?? [])
    .map((row) => ({
      row,
      level: valid ? levelWith(row, yellowMinutes, redMinutes) : row.level,
      before: levelWith(row, saved.yellowMinutes, saved.redMinutes),
    }))
    .filter((r) => r.level !== "ok" || r.before !== "ok")
    .sort((a, b) => RANK[b.level] - RANK[a.level] || RANK[b.before] - RANK[a.before])
  return (
    <Card className="@3xl/main:col-span-2">
      <CardHeader>
        <CardTitle>With these settings, now</CardTitle>
        <CardDescription>Your base as it is this minute, judged by the numbers on this page, before you press Save.</CardDescription>
      </CardHeader>
      <CardContent className="grid gap-6 @3xl/main:grid-cols-2">
        <div className="flex min-w-0 flex-col gap-2 text-sm">
          {!rows ? (
            <p className="text-muted-foreground">Waiting for the game&apos;s Vitals.</p>
          ) : shown.length === 0 ? (
            <p className="text-muted-foreground">Nothing would alert now.</p>
          ) : (
            <ul className="flex flex-col gap-1.5">
              {shown.map(({ row, level, before }) => (
                <li key={row.area} className={cn("flex min-w-0 items-center gap-2", level === "ok" && "text-muted-foreground")}>
                  <span className={cn("size-2 shrink-0 rounded-full", level === "ok" ? "bg-muted-foreground/40" : LEVEL_DOT[level])} aria-hidden />
                  <span className="shrink-0 font-medium">{areaTitle(row.area)}</span>
                  <span className="shrink-0">{level === "ok" ? `no longer ${LEVEL_WORD[before as "watch" | "critical"]}` : LEVEL_WORD[level]}</span>
                  {level !== before && level !== "ok" && <span className="shrink-0 text-xs text-muted-foreground">(was {before === "ok" ? "OK" : LEVEL_WORD[before]})</span>}
                  <span className="truncate text-muted-foreground" title={whyOf(row)}>
                    {whyOf(row)}
                  </span>
                </li>
              ))}
            </ul>
          )}
          {off && <p className="text-xs text-muted-foreground">Alerts are off for this save: the rows still change colour, nothing pops up or sounds.</p>}
        </div>
        <div className="flex min-w-0 flex-col gap-5">
          <Timeline yellowMinutes={yellowMinutes} redMinutes={redMinutes} speed={speed} />
          {speed && <GameTimeTable speed={speed} />}
        </div>
      </CardContent>
    </Card>
  )
}

const RANK = { ok: 0, watch: 1, critical: 2 } as const

/** Why a row is on the list: its minutes left when it is running out, else what is happening now. */
function whyOf(row: VitalsRow): string {
  const minutes = row.runOut?.realMinutesLeft
  if (row.levelNow === "ok" && minutes != null) return minutes < 1 ? "runs out in under a minute" : `runs out in about ${Math.round(minutes)} min`
  return row.status
}

/** One stock running down, from plenty to empty: where Watch and Critical start with these minutes. */
function Timeline({ yellowMinutes, redMinutes, speed }: { yellowMinutes: number; redMinutes: number; speed?: GameSpeed }) {
  const inGame = (minutes: number) => (speed ? ` min ≈ ${fmtGameTime(gameMonthsIn(minutes, speed.value))}` : " min")
  if (!Number.isFinite(yellowMinutes) || !Number.isFinite(redMinutes) || redMinutes >= yellowMinutes) {
    return <p className="text-sm text-muted-foreground">Critical has to be fewer minutes than Watch.</p>
  }
  const span = yellowMinutes * 1.5
  const at = (minutes: number) => `${(100 * (span - minutes)) / span}%`
  return (
    <div className="flex flex-col gap-2 text-xs text-muted-foreground" aria-label={`Watch from ${yellowMinutes} minutes left, Critical from ${redMinutes}`}>
      <span>A stock running down, minutes left:</span>
      <div className="relative flex h-3 overflow-hidden rounded-full">
        <span className="bg-status-good" style={{ width: at(yellowMinutes) }} />
        <span className="bg-status-warning" style={{ width: `${(100 * (yellowMinutes - redMinutes)) / span}%` }} />
        <span className="flex-1 bg-status-critical" />
      </div>
      <div className="relative h-4 tabular-nums">
        <span className="absolute left-0">{Math.round(span)}</span>
        <span className="absolute -translate-x-1/2" style={{ left: at(yellowMinutes) }}>
          Watch at {yellowMinutes}
          {inGame(yellowMinutes)}
        </span>
        <span className="absolute -translate-x-1/2" style={{ left: at(redMinutes) }}>
          Critical at {redMinutes}
          {inGame(redMinutes)}
        </span>
        <span className="absolute right-0">0</span>
      </div>
    </div>
  )
}

/** The speed the game really runs at, and whether Foreman measured it or only knows the speed chosen. */
type GameSpeed = { value: number; measured: boolean }

function gameSpeedOf(vitals: { speedUsed?: number; measuredSpeed?: number | null } | undefined): GameSpeed | undefined {
  if (!vitals?.speedUsed) return undefined
  return { value: vitals.speedUsed, measured: vitals.measuredSpeed != null }
}

const speedWords = (speed: GameSpeed) => `${fmtSpeed(speed.value)}${speed.measured ? "" : " (the speed chosen; not measured yet)"}`

/** Under Watch and Critical: what those real minutes are in the game's calendar at the speed it runs. */
function GameTimeLine({ minutes, speed }: { minutes: number; speed: GameSpeed }) {
  return (
    <p className="text-xs">
      = about <span className="font-medium tabular-nums">{fmtGameTime(gameMonthsIn(minutes, speed.value))}</span> in the game
      <span className="text-muted-foreground">
        {" "}
        · it runs at {speedWords(speed)}, {fmtRealTime(realSecondsOf(1, speed.value))} a game day
      </span>
    </p>
  )
}

const GAME_TIMES = [
  { label: "1 day", days: 1 },
  { label: "10 days", days: 10 },
  { label: "1 month (30 days)", days: 30 },
  { label: "3 months", days: 90 },
  { label: "1 year (12 months)", days: 360 },
]

/** Game time to real time: at a true 1x, and in this game at the speed it really runs. */
function GameTimeTable({ speed }: { speed: GameSpeed }) {
  const same = Math.abs(speed.value - 1) < 0.005
  return (
    <div className="flex flex-col gap-1.5">
      <span className="text-xs text-muted-foreground">How long game time takes on a clock on your desk:</span>
      <Table>
        <TableHeader>
          <TableRow>
            <TableHead>Game time</TableHead>
            <TableHead className="text-right">Real time at 1×</TableHead>
            {!same && <TableHead className="text-right">Real time in your game now ({fmtSpeed(speed.value)})</TableHead>}
          </TableRow>
        </TableHeader>
        <TableBody>
          {GAME_TIMES.map((t) => (
            <TableRow key={t.days}>
              <TableCell>{t.label}</TableCell>
              <TableCell className="text-right tabular-nums">{fmtRealTime(realSecondsOf(t.days, 1))}</TableCell>
              {!same && <TableCell className="text-right font-medium tabular-nums">{fmtRealTime(realSecondsOf(t.days, speed.value))}</TableCell>}
            </TableRow>
          ))}
        </TableBody>
      </Table>
      <p className="text-xs text-muted-foreground">
        The speed button is the most the game will do; a big base or a busy computer runs slower. Foreman measures the real speed over the last
        minute of play{speed.measured ? "" : " (not yet: no minute of play so far)"}.
      </p>
    </div>
  )
}
