"use client"

import { usePathname } from "next/navigation"
import { useTheme } from "next-themes"
import { MoonIcon, PauseIcon, PlayIcon, SunIcon } from "lucide-react"

import { AlertMenu } from "@/components/coi/alert-menu"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Separator } from "@/components/ui/separator"
import { SidebarTrigger, useSidebar } from "@/components/ui/sidebar"
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip"
import { useGameInfo } from "@/hooks/use-coi"
import { navItemFor } from "@/lib/nav"

/** The menu button on small screens, where the menu is a slide-out panel; on wider screens the menu folds from its own foot. */
function MenuToggle() {
  const { isMobile } = useSidebar()
  if (!isMobile) return null
  const label = "Open menu"
  return (
    <>
      <Tooltip>
        <TooltipTrigger asChild>
          <SidebarTrigger className="-ml-1" aria-label={label} />
        </TooltipTrigger>
        <TooltipContent side="bottom">{label}</TooltipContent>
      </Tooltip>
      <Separator orientation="vertical" className="mx-2 data-[orientation=vertical]:h-4" />
    </>
  )
}

export function SiteHeader() {
  const item = navItemFor(usePathname())
  return (
    <header className="flex h-(--header-height) shrink-0 items-center gap-2 border-b transition-[width,height] ease-linear group-has-data-[collapsible=icon]/sidebar-wrapper:h-(--header-height)">
      <div className="flex w-full items-center gap-1 px-4 lg:gap-2 lg:px-6">
        <MenuToggle />
        <h1 className="text-base font-medium">{item.title}</h1>
        <span className="hidden text-sm text-muted-foreground md:inline">{item.description}</span>
        <div className="ml-auto flex items-center gap-2">
          <GameClock />
          <AlertMenu />
          <ThemeToggle />
        </div>
      </div>
    </header>
  )
}

/** Game date as Year · Month · Day, with pause and speed. */
function GameClock() {
  const { data, mock } = useGameInfo()
  if (!data) return null
  const [year, month, day] = data.date.split("-")
  return (
    <div className="flex items-center gap-2">
      {mock && <Badge variant="secondary">Demo data</Badge>}
      <Badge variant="outline" className="gap-1.5 tabular-nums text-muted-foreground">
        {data.isPaused ? <PauseIcon /> : <PlayIcon />}
        {data.isPaused ? "Paused" : `${data.speed}×`}
      </Badge>
      <span className="text-sm tabular-nums text-muted-foreground">
        Year {year} · Month {month} · Day {day}
      </span>
    </div>
  )
}

function ThemeToggle() {
  const { resolvedTheme, setTheme } = useTheme()
  return (
    <Button variant="ghost" size="icon" className="size-8" onClick={() => setTheme(resolvedTheme === "dark" ? "light" : "dark")}>
      <SunIcon className="hidden dark:block" />
      <MoonIcon className="dark:hidden" />
      <span className="sr-only">Toggle theme</span>
    </Button>
  )
}
