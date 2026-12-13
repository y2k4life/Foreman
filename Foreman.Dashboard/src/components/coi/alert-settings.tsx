"use client"

import * as React from "react"
import { zodResolver } from "@hookform/resolvers/zod"
import { RotateCcwIcon, Volume2Icon } from "lucide-react"
import { Controller, useForm, useWatch, type UseFormReturn } from "react-hook-form"

import { Section } from "@/components/dashboard-shell"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Slider } from "@/components/ui/slider"
import { Switch } from "@/components/ui/switch"
import { useAlertsState } from "@/hooks/use-alerts"
import { postModSettings, useGameInfo, useModSettings, useVitals } from "@/hooks/use-coi"
import { areaTitle } from "@/lib/coi/alerts"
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
import type { ModSetting } from "@/lib/coi/types"

/** The short name of each setting on this page; what it does comes from the game (config.json's description). */
const LABELS: Record<SaveSettingName, string> = {
  yellowMinutes: "Yellow when it runs out within",
  redMinutes: "Red when it runs out within",
  alertsEnabled: "Alerts for this save",
  redPopup: "Pop-up",
  redSound: "Sound",
  volumePercent: "Volume",
  redNotification: "Windows notification",
  yellowPopup: "Pop-up when a row turns yellow",
  speedPopup: "Pop-up when the game speed changes a level",
  recoveredPopup: "Pop-up when a row is back to normal",
  gameAlertSound: "Sound on the game's own critical notifications",
  quietWhenPaused: "Quiet while the game is paused",
  repeatMinutes: "Same row alerts again after",
  recoverMinutes: "Back to normal after",
  mutedRows: "Muted rows",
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
        <HowAlertsWork repeatMinutes={watched.repeatMinutes} recoverMinutes={watched.recoverMinutes} />
        {!data && error && (
          <Card className="@3xl/main:col-span-2">
            <CardContent className="text-sm text-muted-foreground">
              {error.offline
                ? "Waiting for the game: the settings are read from the save."
                : "This version of the mod has no settings: the defaults apply (yellow 60, red 30 real minutes)."}
            </CardContent>
          </Card>
        )}

        <Card>
          <CardHeader>
            <CardTitle>When to warn</CardTitle>
            <CardDescription>What counts as a problem. The Vitals page, the alerts and the Foreman Advisor all use these.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-5">
            <NumberField form={form} settings={settings} name="yellowMinutes" unit="real min" />
            <NumberField form={form} settings={settings} name="redMinutes" unit="real min" />
            <FlagField form={form} settings={settings} name="alertsEnabled" />
            {note && <p className="text-sm text-muted-foreground">Note: {note}.</p>}
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Red alerts</CardTitle>
            <CardDescription>How a red row reaches you: it runs out within {watched.redMinutes} real minutes, or is failing now.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-5">
            <FlagField form={form} settings={settings} name="redPopup" disabled={off} />
            <FlagField form={form} settings={settings} name="redSound" disabled={off} />
            <VolumeField form={form} settings={settings} disabled={off || !watched.redSound} />
            <FlagField form={form} settings={settings} name="redNotification" disabled={off} />
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Other pop-ups</CardTitle>
            <CardDescription>Smaller news. Each one also goes on the bell&apos;s list at the top right, pop-up or not.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-5">
            <FlagField form={form} settings={settings} name="yellowPopup" disabled={off} />
            <FlagField form={form} settings={settings} name="speedPopup" disabled={off} />
            <FlagField form={form} settings={settings} name="recoveredPopup" disabled={off} />
            <FlagField form={form} settings={settings} name="gameAlertSound" disabled={off} />
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>How often</CardTitle>
            <CardDescription>Play minutes: time with the game running. Paused time does not count.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-5">
            <NumberField form={form} settings={settings} name="repeatMinutes" unit="play min" disabled={off} />
            <NumberField form={form} settings={settings} name="recoverMinutes" unit="play min" disabled={off} />
            <FlagField form={form} settings={settings} name="quietWhenPaused" disabled={off} />
            <MutedRows form={form} settings={settings} />
          </CardContent>
        </Card>

        <BrowserCard />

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

/** The page's opening: what alerts are and how the numbers work, before any setting; with the save's own minutes. */
function HowAlertsWork({ repeatMinutes, recoverMinutes }: { repeatMinutes: number; recoverMinutes: number }) {
  return (
    <Card className="@3xl/main:col-span-2">
      <CardHeader>
        <CardTitle>How alerts work</CardTitle>
      </CardHeader>
      <CardContent className="text-sm">
        <ul className="flex list-disc flex-col gap-1.5 pl-5">
          <li>
            Foreman watches the rows on the Vitals page every few seconds: power, maintenance, supplies, workers, food, health, Unity, housing, needs
            and waste.
          </li>
          <li>
            For each row Foreman estimates how long until it runs out, for example until the food in storage is gone. It looks at whether the row
            has been going down over the last game months, and gives the answer in <strong>real minutes</strong>: minutes on your clock at the
            speed you play. At 3x things run out three times faster, so a row can change color just because you sped the game up.
          </li>
          <li>
            <strong>Yellow</strong> means it runs out within the yellow minutes: a heads-up on the Vitals page, the bell and the tab title.{" "}
            <strong>Red</strong> means within the red minutes, or failing now: the loud alert, with a pop-up, sound and a Windows notification.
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
    </Card>
  )
}

type FieldProps<Name> = { form: SettingsForm; settings: ModSetting[] | undefined; name: Name; disabled?: boolean }

/** A setting's explanation, from the game; and a note when this version of the mod does not have it. */
function Help({ settings, name, id, extra }: { settings: ModSetting[] | undefined; name: SaveSettingName; id: string; extra?: string }) {
  const setting = settings?.find((s) => s.name === name)
  const missing = settings != null && !setting
  return (
    <p id={id} className="text-xs text-muted-foreground">
      {missing ? "Needs a newer Foreman mod: not in this one." : setting?.description}
      {extra && !missing ? ` ${extra}` : ""}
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
          <Help settings={settings} name={name} id={`${id}-help`} extra={`Default ${DEFAULT_SAVE_SETTINGS[name] ? "on" : "off"}.`} />
        </div>
      )}
    />
  )
}

function NumberField({ form, settings, name, unit, disabled }: FieldProps<NumberSettingName> & { unit: string }) {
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
      <Help settings={settings} name={name} id={`${id}-help`} extra={`Default ${DEFAULT_SAVE_SETTINGS[name]}, ${min} to ${max}.`} />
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
          <Help
            settings={settings}
            name="volumePercent"
            id="setting-volumePercent-help"
            extra={`Default ${DEFAULT_SAVE_SETTINGS.volumePercent} %. Letting go of the slider plays the tones at that volume.`}
          />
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
        <CardDescription>
          Not settings: what the browser allows. Sound plays only after a click on the dashboard each time it loads (any click does it).
          Notifications need one allow, which the browser remembers. With several dashboard tabs open, one plays the sound; all show the pop-ups.
        </CardDescription>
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
          Test plays the sound and sends a notification now. Start over forgets which rows were already alerted and empties the bell; the next check
          starts fresh. No Windows notification? Check that Windows notifications are on for the browser and Focus (Do not disturb) is off.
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
