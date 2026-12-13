import type { Metadata } from "next"

import { AlertSettings } from "@/components/coi/alert-settings"

export const metadata: Metadata = { title: "Settings · Foreman" }

export default function SettingsPage() {
  return <AlertSettings />
}
