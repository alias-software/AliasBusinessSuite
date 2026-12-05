// Dev-only visual fixture: SYNTHETIC accounts (names, ICE numbers and amounts are invented; they match the
// Médina mockups in docs/design/medina/). Never imported by the production entry (src/main.tsx).

export type AccountStatus = "active" | "negotiation" | "prospect" | "atRisk" | "inactive";
export type SectorKey =
  | "packaging"
  | "produce"
  | "plastics"
  | "logistics"
  | "textile"
  | "hospitality"
  | "building"
  | "pharma";
export type CityKey = "casablanca" | "agadir" | "tangier" | "fes" | "marrakech" | "oujda" | "rabat";

export interface FixtureAccount {
  readonly id: string;
  readonly name: string;
  readonly sector: SectorKey;
  readonly ice: string;
  readonly city: CityKey;
  readonly rep: string;
  readonly status: AccountStatus;
  /** 12-month revenue in MAD; undefined for a prospect without revenue. */
  readonly revenue?: number;
  /** ISO date of the last activity. */
  readonly lastActivity: string;
}

export const fixtureAccounts: readonly FixtureAccount[] = [
  {
    id: "c-sah0142",
    name: "Sahara Emballages SA",
    sector: "packaging",
    ice: "000000000000001",
    city: "casablanca",
    rep: "Yasmine Benali",
    status: "active",
    revenue: 4862300,
    lastActivity: "2026-12-04",
  },
  {
    id: "c-sou0087",
    name: "Coopérative Souss Primeurs",
    sector: "produce",
    ice: "000000000000002",
    city: "agadir",
    rep: "Karim El Idrissi",
    status: "active",
    revenue: 2145900,
    lastActivity: "2026-12-03",
  },
  {
    id: "c-rif0213",
    name: "Rif Plastiques Industrie SA",
    sector: "plastics",
    ice: "000000000000003",
    city: "tangier",
    rep: "Karim El Idrissi",
    status: "active",
    revenue: 1904100.5,
    lastActivity: "2026-12-04",
  },
  {
    id: "c-nln0056",
    name: "Noria Logistique Nord SARL",
    sector: "logistics",
    ice: "000000000000004",
    city: "tangier",
    rep: "Salma Tazi",
    status: "negotiation",
    revenue: 1378450,
    lastActivity: "2026-12-01",
  },
  {
    id: "c-fes0031",
    name: "Fès Textiles Modernes SA",
    sector: "textile",
    ice: "000000000000005",
    city: "fes",
    rep: "Yasmine Benali",
    status: "atRisk",
    revenue: 986200,
    lastActivity: "2026-11-22",
  },
  {
    id: "c-mhs0119",
    name: "Marrakech Hôtellerie Services",
    sector: "hospitality",
    ice: "000000000000006",
    city: "marrakech",
    rep: "Salma Tazi",
    status: "active",
    revenue: 742600,
    lastActivity: "2026-12-04",
  },
  {
    id: "c-omb0074",
    name: "Oriental Matériaux BTP SARL",
    sector: "building",
    ice: "000000000000007",
    city: "oujda",
    rep: "Omar Chraibi",
    status: "inactive",
    revenue: 318750,
    lastActivity: "2026-10-01",
  },
  {
    id: "c-rdp0009",
    name: "Rabat Distribution Pharma",
    sector: "pharma",
    ice: "000000000000008",
    city: "rabat",
    rep: "Omar Chraibi",
    status: "prospect",
    lastActivity: "2026-12-03",
  },
];

export const fixtureCompanies = [
  { id: "atlas-agro", name: "Atlas Agro Industries SARL", detail: "X3 · AAI" },
  { id: "atlas-dist", name: "Atlas Distribution Maroc SA", detail: "X3 · ADM" },
] as const;

export const fixtureUser = { name: "Yasmine Benali" } as const;
