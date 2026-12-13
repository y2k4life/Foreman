"use client"

import { zodResolver } from "@hookform/resolvers/zod"
import { Volume2Icon } from "lucide-react"
import { Controller, useForm, type Control } from "react-hook-form"
import type { z } from "zod"

import { Section } from "@/components/dashboard-shell"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from "@/components/ui/card"
import { Label } from "@/components/ui/label"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"
import { Separator } from "@/components/ui/separator"
import { Slider } from "@/components/ui/slider"
import { Switch } from "@/components/ui/switch"
import { useAlertsState } from "@/hooks/use-alerts"
import { useGameInfo } from "@/hooks/use-coi"
import { alertPrefsSchema, areaTitle, DEFAULT_PREFS, type AlertPrefs } from "@/lib/coi/alerts"

type PrefsInput = z.input<typeof alertPrefsSchema>
type FlagName = "redToast" | "redSound" | "redNotify" | "yellowToast" | "speedToast" | "recoveredToast" | "gameAlertSound" | "quietWhenPaused"

const MINUTE_CHOICES = [0, 1, 2, 5, 10, 15, 30] as const

/** The Settings page: what alerts do (sound, notifications, toasts) and when they come. Saved in this browser. */
export function AlertSettings() {
  const alerts = useAlertsState()
  const { mock } = useGameInfo()
  const { prefs, setPrefs } = alerts
  const form = useForm<PrefsInput, unknown, AlertPrefs>({ resolver: zodResolver(alertPrefsSchema), values: prefs })

  // Every change is checked against the schema and saved at once: there is no Save button to forget.
  const save = () => void form.handleSubmit(setPrefs)()
  const needsClick = !alerts.soundReady || alerts.permission === "default"

  return (
    <Section>
      <div className="grid gap-4 @3xl/main:grid-cols-2">
        <Card>
          <CardHeader>
            <CardTitle>This browser</CardTitle>
            <CardDescription>Browsers only play sound after a click on the page, once per load. One open dashboard tab speaks; the others show the same pop-ups.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-2 text-sm">
            <StatusLine label="Sound" value={alerts.soundReady ? "On for this page" : "Needs a click"} />
            <StatusLine label="Notifications" value={permissionText(alerts.permission)} />
            <StatusLine label="This tab" value={alerts.speaking ? "Speaking" : "Another tab is speaking"} />
            <div className="mt-2 flex flex-wrap gap-2">
              {needsClick && (
                <Button size="sm" onClick={() => void alerts.enable()}>
                  <Volume2Icon />
                  Turn on sound and notifications
                </Button>
              )}
              <Button size="sm" variant="outline" onClick={alerts.test}>
                Test
              </Button>
              <Button size="sm" variant="outline" onClick={alerts.startOver}>
                Start over
              </Button>
              {mock && (
                <Button size="sm" variant="outline" onClick={alerts.fillDemo}>
                  Fill the bell (demo)
                </Button>
              )}
            </div>
            <p className="text-xs text-muted-foreground">
              Test plays the sound and sends a notification now. Start over forgets what was already alerted and empties the bell; the next check is the new starting point. No Windows notification? Check that Windows notifications are on for the browser and Focus (Do not disturb) is off.
            </p>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Red</CardTitle>
            <CardDescription>Runs out within 30 real minutes, or broken now.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-3">
            <FlagField control={form.control} onSave={save} name="redToast" label="Pop-up that stays until closed" />
            <FlagField control={form.control} onSave={save} name="redSound" label="Sound" />
            <Controller
              control={form.control}
              name="volume"
              render={({ field }) => (
                <div className="flex items-center gap-3 pl-1">
                  <Label className="w-16 text-muted-foreground">Volume</Label>
                  <Slider
                    value={[Number(field.value ?? DEFAULT_PREFS.volume) * 100]}
                    min={0}
                    max={100}
                    step={5}
                    onValueChange={([value]) => field.onChange(value / 100)}
                    onValueCommit={([value]) => {
                      save()
                      alerts.playSound(value / 100)
                    }}
                    aria-label="Volume"
                  />
                </div>
              )}
            />
            <FlagField control={form.control} onSave={save} name="redNotify" label="Browser notification" />
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Other changes</CardTitle>
            <CardDescription>Each one also goes on the bell&apos;s list.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-3">
            <FlagField control={form.control} onSave={save} name="yellowToast" label="Pop-up when a row turns yellow" />
            <FlagField control={form.control} onSave={save} name="speedToast" label="Pop-up when the speed changes a level" />
            <FlagField control={form.control} onSave={save} name="recoveredToast" label="Pop-up when a row is back to normal" />
            <FlagField control={form.control} onSave={save} name="gameAlertSound" label="Sound on the game's own critical notifications" />
            <FlagField control={form.control} onSave={save} name="quietWhenPaused" label="Quiet while the game is paused" />
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Timing</CardTitle>
            <CardDescription>In play minutes: time with the game running.</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-3">
            <MinutesField control={form.control} onSave={save} name="repeatMinutes" label="Same row sounds again after" />
            <MinutesField control={form.control} onSave={save} name="recoverMinutes" label="Back to normal after" />
            {prefs.muted.length > 0 && (
              <>
                <Separator />
                <span className="text-sm font-medium">Muted rows</span>
                <div className="flex flex-wrap gap-2">
                  {prefs.muted.map((area) => (
                    <Button key={area} variant="outline" size="sm" onClick={() => alerts.setMuted(area, false)}>
                      {areaTitle(area)}: unmute
                    </Button>
                  ))}
                </div>
              </>
            )}
          </CardContent>
          <CardFooter>
            <Button variant="outline" size="sm" onClick={() => setPrefs(DEFAULT_PREFS)}>
              Reset to defaults
            </Button>
          </CardFooter>
        </Card>
      </div>
    </Section>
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

type FieldProps<Name> = { control: Control<PrefsInput, unknown, AlertPrefs>; name: Name; label: string; onSave: () => void }

function FlagField({ control, name, label, onSave }: FieldProps<FlagName>) {
  const id = `alert-pref-${name}`
  return (
    <Controller
      control={control}
      name={name}
      render={({ field }) => (
        <div className="flex items-center justify-between gap-3">
          <Label htmlFor={id} className="font-normal">
            {label}
          </Label>
          <Switch
            id={id}
            checked={Boolean(field.value)}
            onCheckedChange={(checked) => {
              field.onChange(checked)
              onSave()
            }}
          />
        </div>
      )}
    />
  )
}

function MinutesField({ control, name, label, onSave }: FieldProps<"repeatMinutes" | "recoverMinutes">) {
  return (
    <Controller
      control={control}
      name={name}
      render={({ field }) => (
        <div className="flex items-center justify-between gap-3">
          <Label className="font-normal">{label}</Label>
          <Select value={String(field.value)} onValueChange={(value) => {
              field.onChange(Number(value))
              onSave()
            }}>
            <SelectTrigger size="sm" className="w-36">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {MINUTE_CHOICES.filter((m) => name === "recoverMinutes" || m > 0).map((m) => (
                <SelectItem key={m} value={String(m)}>
                  {m === 0 ? "at once" : `${m} play min`}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
      )}
    />
  )
}
