import { BoxesIcon, SettingsIcon, UtensilsIcon, CloudFogIcon, DropletIcon, FlaskConicalIcon, HeartPulseIcon, FactoryIcon, GlobeIcon, LayoutDashboardIcon, MapIcon, MountainIcon, ShipIcon, SproutIcon, UsersIcon, WarehouseIcon, ZapIcon, type LucideIcon } from "lucide-react"

export type NavItem = { title: string; url: string; icon: LucideIcon; description: string }

export const NAV: NavItem[] = [
  { title: "Overview", url: "/", icon: LayoutDashboardIcon, description: "What needs attention right now" },
  { title: "Vitals", url: "/vitals", icon: HeartPulseIcon, description: "What starts a death spiral, and when it runs out" },
  { title: "Map", url: "/map", icon: MapIcon, description: "Buildings and belts on the map, by status or type" },
  { title: "Terrain", url: "/terrain", icon: MountainIcon, description: "Land, sea depth and ore, to plan crossings to other islands" },
  { title: "Storages", url: "/storages", icon: WarehouseIcon, description: "Fill, contents and connections" },
  { title: "Machines", url: "/machines", icon: FactoryIcon, description: "Machine time by building and recipe" },
  { title: "Products", url: "/products", icon: BoxesIcon, description: "Stock, production and consumption" },
  { title: "Power", url: "/power", icon: ZapIcon, description: "Grid demand, power drops, turbines and boilers" },
  { title: "Water", url: "/water", icon: DropletIcon, description: "Stock, groundwater, the settlement's water and waste water" },
  { title: "Pollution", url: "/pollution", icon: CloudFogIcon, description: "Health lost to pollution, and which buildings make it" },
  { title: "Research", url: "/research", icon: FlaskConicalIcon, description: "Progress, queue, labs and what is left to unlock" },
  { title: "Workers", url: "/people", icon: UsersIcon, description: "Population, housing, workers and food" },
  { title: "Food", url: "/food", icon: UtensilsIcon, description: "Carbs, protein, vitamins and treats: eaten vs made, shelf vs storage, best crops" },
  { title: "Farms", url: "/farms", icon: SproutIcon, description: "Crops, harvests, water and fertility" },
  { title: "Ships", url: "/ships", icon: ShipIcon, description: "Cargo ships, oil rigs and whether imports keep up" },
  { title: "World", url: "/world", icon: GlobeIcon, description: "Main ship, locations, enemies and repairs" },
  { title: "Settings", url: "/settings", icon: SettingsIcon, description: "Alerts: sound, notifications, pop-ups and timing" },
]

export const navItemFor = (path: string) => NAV.find((n) => n.url === path) ?? NAV[0]
