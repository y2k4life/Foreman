"use client"

import Link from "next/link"
import { usePathname } from "next/navigation"

import {
  SidebarGroup,
  SidebarGroupContent,
  SidebarMenu,
  SidebarMenuBadge,
  SidebarMenuButton,
  SidebarMenuItem,
} from "@/components/ui/sidebar"
import type { NavItem } from "@/lib/nav"
import { cn } from "@/lib/utils"

export function NavMain({
  items,
  counts,
  tones,
}: {
  items: NavItem[]
  counts?: Partial<Record<string, number>>
  /** A badge in the critical color (it always shows a count, so the color is never alone). */
  tones?: Partial<Record<string, "critical">>
}) {
  const pathname = usePathname()
  return (
    <SidebarGroup>
      <SidebarGroupContent>
        <SidebarMenu>
          {items.map((item) => (
            <SidebarMenuItem key={item.url}>
              <SidebarMenuButton asChild tooltip={item.title} isActive={pathname === item.url}>
                <Link href={item.url}>
                  <item.icon />
                  <span>{item.title}</span>
                </Link>
              </SidebarMenuButton>
              {!!counts?.[item.url] && (
                <SidebarMenuBadge className={cn("tabular-nums", tones?.[item.url] === "critical" && "bg-status-critical text-white")}>
                  {counts[item.url]}
                </SidebarMenuBadge>
              )}
            </SidebarMenuItem>
          ))}
        </SidebarMenu>
      </SidebarGroupContent>
    </SidebarGroup>
  )
}
