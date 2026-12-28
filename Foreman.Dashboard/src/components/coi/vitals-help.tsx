"use client";

import { useSyncExternalStore } from "react";
import Link from "next/link";
import { ChevronDownIcon, ChevronUpIcon, InfoIcon } from "lucide-react";

import { Button } from "@/components/ui/button";
import {
  Card,
  CardAction,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from "@/components/ui/card";
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover";
import { fmtSpeed } from "@/lib/coi/format";
import type { Vitals, VitalsRow } from "@/lib/coi/types";
import { LEVEL_NAMES, levelWhy } from "@/lib/coi/vitals-why";

import { LevelBadge } from "./vitals-view";

const HOW_TO_READ_KEY = "foreman.vitals.howToRead.v1";
const HOW_TO_READ_EVENT = "foreman-how-to-read";

// Open unless folded once; kept in localStorage, so every tab shows the same.
function subscribe(onChange: () => void) {
  window.addEventListener("storage", onChange);
  window.addEventListener(HOW_TO_READ_EVENT, onChange);
  return () => {
    window.removeEventListener("storage", onChange);
    window.removeEventListener(HOW_TO_READ_EVENT, onChange);
  };
}

function readOpen(): boolean {
  try {
    return window.localStorage.getItem(HOW_TO_READ_KEY) !== "closed";
  } catch {
    return true;
  }
}

function writeOpen(open: boolean) {
  try {
    window.localStorage.setItem(HOW_TO_READ_KEY, open ? "open" : "closed");
  } catch {
    // Storage blocked: nothing to keep.
  }
  window.dispatchEvent(new Event(HOW_TO_READ_EVENT));
}

/**
 * How the Vitals rows are judged, where the player reads them (not in Settings): the two lines in real minutes at the
 * speed now, why the speed moves them, and the hold after a fix. Open on the first visit; folded, it stays folded.
 */
export function HowToRead({ vitals }: { vitals: Vitals | undefined }) {
  const open = useSyncExternalStore(subscribe, readOpen, () => true);
  const toggle = () => writeOpen(!open);

  const red = vitals?.thresholds.redMinutes ?? 30;
  const yellow = vitals?.thresholds.yellowMinutes ?? 60;
  const speed = vitals?.speedUsed ?? 1;
  const secondsPerMonth = Math.round(60 / speed);

  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <InfoIcon className="size-4 text-muted-foreground" aria-hidden />
          How to read this
        </CardTitle>
        <CardDescription>
          Critical below {red} real minutes, Watch below {yellow}, at{" "}
          {fmtSpeed(speed)}
        </CardDescription>
        <CardAction>
          <Button
            variant="ghost"
            size="sm"
            onClick={toggle}
            aria-expanded={open}
            aria-controls="how-to-read"
          >
            {open ? "Hide" : "Show"}
            {open ? <ChevronUpIcon /> : <ChevronDownIcon />}
          </Button>
        </CardAction>
      </CardHeader>
      {open && (
        <CardContent id="how-to-read" className="text-sm">
          <ul className="flex list-disc flex-col gap-1.5 pl-5">
            <li>
              Each row asks one question:{" "}
              <strong>how long until this runs out?</strong> Foreman looks at
              what makes and uses it now and over the last game months, and
              answers in <strong>real minutes</strong>, on your clock.
            </li>
            <li>
              <div className="flex flex-col gap-1.5">
                <span>Next to each row&apos;s name is its level:</span>
                <span className="flex flex-col gap-1">
                  <span className="flex items-center gap-2">
                    <LevelBadge level="critical" />
                    <span>
                      runs out within {red} real minutes, or is failing now. Act
                      now: it can cascade.
                    </span>
                  </span>
                  <span className="flex items-center gap-2">
                    <LevelBadge level="watch" />
                    <span>
                      runs out within {yellow} real minutes. Going the wrong
                      way.
                    </span>
                  </span>
                  <span className="flex items-center gap-2">
                    <LevelBadge level="ok" />
                    <span>neither.</span>
                  </span>
                </span>
                <span>
                  <strong>Click a row&apos;s level to see why</strong>: how many
                  minutes are left, against which line, at what speed.
                </span>
              </div>
            </li>
            <li>
              The speed changes the minutes, not your base. At {fmtSpeed(speed)}{" "}
              a game month lasts {secondsPerMonth} seconds, so the same stock
              runs out{" "}
              {speed > 1
                ? `${fmtSpeed(speed)} sooner than at 1x`
                : "at the pace you see"}
              . Speeding up can turn a row yellow or red; slowing down gives you
              time.
            </li>
            <li>
              Worse shows at once; better shows only after it holds for a game
              month (food: 6, a crop has to grow). A fix has to last before the
              alarm stops, so a row on the edge does not flip back and forth.
            </li>
            <li>
              Some rows go no higher than Watch (housing, for one): running
              short there hurts slowly.
            </li>
          </ul>
          <p className="mt-3 text-muted-foreground">
            The {red} and {yellow} minutes are yours to change:{" "}
            <Link
              href="/settings"
              className="font-medium text-foreground underline underline-offset-4"
            >
              Settings
            </Link>
            .
          </p>
        </CardContent>
      )}
    </Card>
  );
}

/** A row's badge that opens why it has that level: the line it crossed, the speed, and any hold. */
export function LevelWhy({ row, vitals }: { row: VitalsRow; vitals: Vitals }) {
  const why = levelWhy(row, vitals.thresholds, vitals.speedUsed);
  return (
    <Popover>
      <PopoverTrigger asChild>
        <button
          type="button"
          className="w-fit cursor-pointer rounded-md transition-opacity hover:opacity-80 focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
          aria-label={`${LEVEL_NAMES[row.level]}: why`}
          title="Why this level?"
        >
          <LevelBadge level={row.level} />
        </button>
      </PopoverTrigger>
      <PopoverContent className="w-80 text-sm" align="start">
        <ul className="flex flex-col gap-2">
          {why.map((line) => (
            <li key={line}>{line}</li>
          ))}
        </ul>
        <Link
          href="/settings"
          className="mt-3 block text-xs text-muted-foreground underline underline-offset-4"
        >
          Change the minutes in Settings
        </Link>
      </PopoverContent>
    </Popover>
  );
}
