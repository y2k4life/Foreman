"use client"

import * as React from "react"
import Link from "next/link"
import { WrenchIcon } from "lucide-react"

import { NavMain } from "@/components/nav-main"
import { NavStatus } from "@/components/nav-status"
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
} from "@/components/ui/sidebar"
import { useAlertsState } from "@/hooks/use-alerts"
import { useBuildings, useNetwork } from "@/hooks/use-coi"
import { groupsOf, storagesOf } from "@/lib/coi/derive"
import { NAV } from "@/lib/nav"

export function AppSidebar({ ...props }: React.ComponentProps<typeof Sidebar>) {
  const { data: network, graph } = useNetwork()
  const { data: buildings } = useBuildings()
  const alerts = useAlertsState()

  // Badges count what needs a look: storages at either limit, machine groups with a problem, vitals rows not OK.
  const counts = React.useMemo(() => {
    const storages = network && graph ? storagesOf(network, graph).filter((s) => s.status === "full" || s.status === "empty").length : 0
    const machines = buildings ? groupsOf(buildings).filter((g) => g.flags.some((f) => f !== "backedUp")).length : 0
    return { "/storages": storages, "/machines": machines, "/vitals": alerts.counts.watch + alerts.counts.critical }
  }, [network, graph, buildings, alerts.counts])
  // Vitals: red while any row is critical.
  const tones = alerts.counts.critical > 0 ? { "/vitals": "critical" as const } : undefined

  return (
    <Sidebar collapsible="icon" {...props}>
      <SidebarHeader>
        <SidebarMenu>
          <SidebarMenuItem>
            <SidebarMenuButton asChild className="data-[slot=sidebar-menu-button]:p-1.5!">
              <Link href="/">
                <WrenchIcon className="size-5!" />
                <span className="text-base font-semibold">Foreman</span>
              </Link>
            </SidebarMenuButton>
          </SidebarMenuItem>
        </SidebarMenu>
      </SidebarHeader>
      <SidebarContent>
        <NavMain items={NAV} counts={counts} tones={tones} />
      </SidebarContent>
      <SidebarFooter>
        <NavStatus />
      </SidebarFooter>
    </Sidebar>
  )
}
