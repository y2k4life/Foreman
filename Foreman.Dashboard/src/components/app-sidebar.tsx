"use client"

import * as React from "react"
import Link from "next/link"
import { RadarIcon } from "lucide-react"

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
import { useBuildings, useNetwork } from "@/hooks/use-coi"
import { groupsOf, storagesOf } from "@/lib/coi/derive"
import { NAV } from "@/lib/nav"

export function AppSidebar({ ...props }: React.ComponentProps<typeof Sidebar>) {
  const { data: network, graph } = useNetwork()
  const { data: buildings } = useBuildings()

  // Badges count what needs a look: storages at either limit, and machine groups with a problem.
  const counts = React.useMemo(() => {
    const storages = network && graph ? storagesOf(network, graph).filter((s) => s.status === "full" || s.status === "empty").length : 0
    const machines = buildings ? groupsOf(buildings).filter((g) => g.flags.some((f) => f !== "backedUp")).length : 0
    return { "/storages": storages, "/machines": machines }
  }, [network, graph, buildings])

  return (
    <Sidebar collapsible="icon" {...props}>
      <SidebarHeader>
        <SidebarMenu>
          <SidebarMenuItem>
            <SidebarMenuButton asChild className="data-[slot=sidebar-menu-button]:p-1.5!">
              <Link href="/">
                <RadarIcon className="size-5!" />
                <span className="text-base font-semibold">Foreman</span>
              </Link>
            </SidebarMenuButton>
          </SidebarMenuItem>
        </SidebarMenu>
      </SidebarHeader>
      <SidebarContent>
        <NavMain items={NAV} counts={counts} />
      </SidebarContent>
      <SidebarFooter>
        <NavStatus />
      </SidebarFooter>
    </Sidebar>
  )
}
