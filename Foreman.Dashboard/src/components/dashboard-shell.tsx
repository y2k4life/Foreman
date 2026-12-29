import { AppSidebar } from "@/components/app-sidebar"
import { AlertWatcher } from "@/components/coi/alert-watcher"
import { DetailPanelProvider } from "@/components/coi/detail-panel"
import { SiteHeader } from "@/components/site-header"
import { RememberedSidebarProvider } from "@/components/sidebar-state"
import { SidebarInset } from "@/components/ui/sidebar"

/** The page frame: inset sidebar, sticky header, a container-query main area, and the alerts (one watcher per page). */
export function DashboardShell({ children }: { children: React.ReactNode }) {
  return (
    <AlertWatcher>
      <RememberedSidebarProvider
        style={{ "--sidebar-width": "calc(var(--spacing) * 60)", "--header-height": "calc(var(--spacing) * 12)" } as React.CSSProperties}
      >
        <AppSidebar variant="inset" />
        <SidebarInset>
          <SiteHeader />
          <div className="flex flex-1 flex-col">
            <div className="@container/main flex flex-1 flex-col gap-2">
              <div className="flex flex-col gap-4 py-4 md:gap-6 md:py-6">
                <DetailPanelProvider>{children}</DetailPanelProvider>
              </div>
            </div>
          </div>
        </SidebarInset>
      </RememberedSidebarProvider>
    </AlertWatcher>
  )
}

/** A panel in the page body, padded to line up with the section cards. */
export function Section({ children }: { children: React.ReactNode }) {
  return <div className="px-4 lg:px-6">{children}</div>
}
