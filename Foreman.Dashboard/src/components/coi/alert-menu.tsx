"use client"

import * as React from "react"
import { zodResolver } from "@hookform/resolvers/zod"
import { BellIcon, BellOffIcon, BellRingIcon, Volume2Icon } from "lucide-react"
import { Controller, useForm, type Control } from "react-hook-form"
import type { z } from "zod"

import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Label } from "@/components/ui/label"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"
import { Separator } from "@/components/ui/separator"
import { Sheet, SheetContent, SheetDescription, SheetFooter, SheetHeader, SheetTitle, SheetTrigger } from "@/components/ui/sheet"
import { Slider } from "@/components/ui/slider"
import { Switch } from "@/components/ui/switch"
import { useAlertsState } from "@/hooks/use-alerts"
import { alertPrefsSchema, areaTitle, DEFAULT_PREFS, type AlertPrefs } from "@/lib/coi/alerts"
import { cn } from "@/lib/utils"

type PrefsInput = z.input<typeof alertPrefsSchema>
type FlagName = "redToast" | "redSound" | "redNotify" | "yellowToast" | "speedToast" | "recoveredToast" | "gameAlertSound" | "quietWhenPaused"

const MINUTE_CHOICES = [0, 1, 2, 5, 10, 15, 30] as const

/** The bell in the header: rows not OK, the one click browsers need, which tab speaks, and the delivery settings. */
export function AlertMenu() {
  const alerts = useAlertsState()
  const { counts, prefs, setPrefs } = alerts
  const total = counts.watch + counts.critical
  const form = useForm<PrefsInput, unknown, AlertPrefs>({ resolver: zodResolver(alertPrefsSchema), values: prefs })

  // Every change is checked against the schema and saved at once: there is no Save button to forget.
  const save = () => void form.handleSubmit(setPrefs)()

  const needsClick = !alerts.soundReady || alerts.permission === "default"
  const Icon = counts.critical > 0 ? BellRingIcon : total > 0 ? BellIcon : BellOffIcon

  return (
    <Sheet>
      <SheetTrigger asChild>
        <Button variant="ghost" size="sm" className="relative gap-1.5" aria-label={`Alerts: ${total} rows need a look`}>
          <Icon className={cn(counts.critical > 0 && "text-status-critical", counts.critical === 0 && total > 0 && "text-status-warning")} />
          {total > 0 && <span className="tabular-nums">{total}</span>}
          {needsClick && <span className="absolute top-1 right-1 size-1.5 rounded-full bg-status-warning" aria-hidden />}
        </Button>
      </SheetTrigger>
      <SheetContent className="w-full overflow-y-auto sm:max-w-md">
        <SheetHeader>
          <SheetTitle>Alerts</SheetTitle>
          <SheetDescription>
            {counts.critical} critical, {counts.watch} watch. Red sounds and notifies; yellow shows on the Vitals badge, the tab title and the tab icon.
          </SheetDescription>
        </SheetHeader>

        <div className="flex flex-col gap-4 px-4">
          <div className="flex flex-col gap-2 rounded-lg border p-3 text-sm">
            <div className="flex items-center justify-between gap-2">
              <span>Sound</span>
              <Badge variant="outline">{alerts.soundReady ? "On for this page" : "Needs a click"}</Badge>
            </div>
            <div className="flex items-center justify-between gap-2">
              <span>Notifications</span>
              <Badge variant="outline">{permissionText(alerts.permission)}</Badge>
            </div>
            <div className="flex items-center justify-between gap-2">
              <span>This tab</span>
              <Badge variant="outline">{alerts.speaking ? "Speaking" : "Another tab is speaking"}</Badge>
            </div>
            {needsClick && (
              <Button size="sm" className="mt-1" onClick={() => void alerts.enable()}>
                <Volume2Icon />
                Turn on sound and notifications
              </Button>
            )}
            <p className="text-xs text-muted-foreground">
              Browsers only play sound after a click on the page, once per load. One open dashboard tab speaks; the others show the same toasts.
            </p>
          </div>

          <form className="flex flex-col gap-3" onSubmit={(event) => event.preventDefault()}>
            <h3 className="text-sm font-medium">Red (runs out within 30 real minutes, or broken now)</h3>
            <FlagField control={form.control} onSave={save} name="redToast" label="Toast that stays until closed" />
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

            <Separator />
            <h3 className="text-sm font-medium">Other changes</h3>
            <FlagField control={form.control} onSave={save} name="yellowToast" label="Toast when a row turns yellow" />
            <FlagField control={form.control} onSave={save} name="speedToast" label="Toast when the speed changes a level" />
            <FlagField control={form.control} onSave={save} name="recoveredToast" label="Toast when a row is back to normal" />
            <FlagField control={form.control} onSave={save} name="gameAlertSound" label="Sound on the game's own critical notifications" />
            <FlagField control={form.control} onSave={save} name="quietWhenPaused" label="Quiet while the game is paused" />

            <Separator />
            <MinutesField control={form.control} onSave={save} name="repeatMinutes" label="Same row sounds again after" />
            <MinutesField control={form.control} onSave={save} name="recoverMinutes" label="Back to normal after" />

            {prefs.muted.length > 0 && (
              <>
                <Separator />
                <h3 className="text-sm font-medium">Muted rows</h3>
                <div className="flex flex-wrap gap-2">
                  {prefs.muted.map((area) => (
                    <Button key={area} variant="outline" size="sm" onClick={() => alerts.setMuted(area, false)}>
                      {areaTitle(area)}: unmute
                    </Button>
                  ))}
                </div>
              </>
            )}
          </form>
        </div>

        <SheetFooter>
          <Button variant="outline" onClick={() => setPrefs(DEFAULT_PREFS)}>
            Reset to defaults
          </Button>
        </SheetFooter>
      </SheetContent>
    </Sheet>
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
