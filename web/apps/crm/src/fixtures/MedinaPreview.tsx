// Dev-only visual fixture of the Médina restyle (owner decision D-26): the application shell and a customer
// list built from the shared components with SYNTHETIC data (./accounts.ts). Served by the Vite dev server at
// /fixtures/medina.html for screenshots and design review; not part of the production build (vite build only
// bundles index.html → src/main.tsx, which never imports this folder). The real accounts screens are T08.
import { useFormatters, useTranslation } from "@alias/i18n";
import {
  Amount,
  AppShell,
  Badge,
  Button,
  CompanySwitcher,
  DataTable,
  Input,
  LanguageSwitcher,
  Monogram,
  PageHeader,
  Pagination,
  UserMenu,
  type BadgeTone,
  type DataTableColumn,
  type NavigationItem,
} from "@alias/ui";
import {
  ArrowLeftRight,
  Check,
  CirclePause,
  Plus,
  Search,
  Target,
  TriangleAlert,
  Upload,
  type LucideIcon,
} from "lucide-react";
import { useMemo, useState } from "react";
import {
  fixtureAccounts,
  fixtureCompanies,
  fixtureUser,
  type AccountStatus,
  type FixtureAccount,
} from "./accounts";

const statusBadge: Record<AccountStatus, { readonly tone: BadgeTone; readonly icon: LucideIcon }> =
  {
    active: { tone: "success", icon: Check },
    negotiation: { tone: "info", icon: ArrowLeftRight },
    prospect: { tone: "discovery", icon: Target },
    atRisk: { tone: "warning", icon: TriangleAlert },
    inactive: { tone: "neutral", icon: CirclePause },
  };

const navigationIds = [
  "dashboard",
  "accounts",
  "contacts",
  "leads",
  "opportunities",
  "quotes",
  "tasks",
  "activities",
  "reports",
] as const;

const savedViews = [
  ["all", 214],
  ["mine", 58],
  ["atRisk", 9],
  ["idle", 17],
] as const;

function StatusBadge({ status }: { readonly status: AccountStatus }) {
  const { t } = useTranslation("fixture");
  const { tone, icon } = statusBadge[status];
  return (
    <Badge tone={tone} icon={icon}>
      {t(`status.${status}`)}
    </Badge>
  );
}

function Revenue({ account }: { readonly account: FixtureAccount }) {
  const { t } = useTranslation("fixture");
  return account.revenue === undefined ? (
    // Review N-7: the dash is decorative; the meaning is visually hidden text.
    <span>
      <span aria-hidden="true">—</span>
      <span className="sr-only">{t("table.noRevenue")}</span>
    </span>
  ) : (
    <Amount value={account.revenue} className="font-semibold text-fg-strong" />
  );
}

export function MedinaPreview() {
  const { t } = useTranslation(["fixture", "crm"]);
  const format = useFormatters();
  const [company, setCompany] = useState<string>(fixtureCompanies[0].id);
  const [view, setView] = useState<string>("all");
  const [page, setPage] = useState(1);

  const navigation = useMemo<readonly NavigationItem[]>(
    () =>
      navigationIds.map((id) => ({
        id,
        label: t(`nav.${id}`),
        href: `#${id}`,
        current: id === "accounts",
      })),
    [t],
  );

  const columns = useMemo<readonly DataTableColumn<FixtureAccount>[]>(
    () => [
      {
        id: "account",
        header: t("table.account"),
        primary: true,
        cell: (account) => (
          <span className="flex min-w-0 items-center gap-3">
            <Monogram name={account.name} tone={account.id === "c-sah0142" ? "ink" : "sand"} />
            <span className="flex min-w-0 flex-col">
              <a
                href={`#${account.id}`}
                className="truncate font-semibold text-fg hover:text-fg-link-hover hover:underline"
              >
                {account.name}
              </a>
              {/* Second line hidden in the compact density (one-line rows). */}
              <span className="truncate text-xs text-fg-muted in-data-[density=compact]:hidden">
                {t(`sector.${account.sector}`)}
              </span>
            </span>
          </span>
        ),
      },
      {
        id: "stage",
        header: t("table.stage"),
        cell: (account) => <StatusBadge status={account.status} />,
      },
      {
        id: "revenue",
        header: t("table.revenue"),
        align: "end",
        cell: (account) => <Revenue account={account} />,
      },
      {
        id: "city",
        header: t("table.city"),
        // Review F3: short values never wrap.
        cell: (account) => <span className="whitespace-nowrap">{t(`city.${account.city}`)}</span>,
      },
      {
        id: "ice",
        header: t("table.ice"),
        // Review F1: from 1440 px only, so the list fits at 1280 px without scrolling.
        hideBelow: "wide",
        cell: (account) => <span className="text-sm tabular-nums">{account.ice}</span>,
      },
      {
        id: "rep",
        header: t("table.rep"),
        cell: (account) => <span className="whitespace-nowrap">{account.rep}</span>,
      },
      {
        id: "lastActivity",
        header: t("table.lastActivity"),
        cell: (account) => (
          <span className="whitespace-nowrap text-fg-muted">
            {format.date(account.lastActivity)}
          </span>
        ),
      },
    ],
    [t, format],
  );

  return (
    <AppShell
      productName={t("crm:app.product")}
      navigation={navigation}
      onNavigate={(_item, event) => {
        event.preventDefault();
      }}
      headerEnd={
        <>
          <CompanySwitcher companies={fixtureCompanies} currentId={company} onSelect={setCompany} />
          <LanguageSwitcher />
          <UserMenu user={{ name: fixtureUser.name, detail: t("user.role") }} />
        </>
      }
    >
      <PageHeader
        title={t("page.title")}
        description={t("page.description", {
          accounts: format.number(214),
          reps: format.number(6),
        })}
        actions={
          <>
            <Button variant="secondary" icon={<Upload aria-hidden="true" />}>
              {t("page.import")}
            </Button>
            <Button icon={<Plus aria-hidden="true" />}>{t("page.create")}</Button>
          </>
        }
      />

      <div className="flex flex-col gap-4">
        {/* Review F2 / New-1: saved views above the search until xl (1280 px); in one row the views keep
            their full width and the search shrinks, so no tab is clipped. */}
        <div className="flex flex-col gap-3 xl:flex-row xl:items-center">
          <div
            role="group"
            aria-label={t("views.label")}
            className="-mx-4 flex gap-1 overflow-x-auto px-4 md:mx-0 md:inline-flex md:self-start md:rounded-full xl:shrink-0 md:bg-surface-sunken md:p-1"
          >
            {savedViews.map(([id, count]) => (
              <button
                key={id}
                type="button"
                aria-pressed={view === id}
                onClick={() => {
                  setView(id);
                }}
                className="inline-flex h-9 shrink-0 items-center gap-1.5 rounded-full border border-border bg-surface px-3.5 text-sm font-medium whitespace-nowrap text-fg aria-pressed:border-transparent aria-pressed:bg-action aria-pressed:font-semibold aria-pressed:text-on-action md:border-transparent md:bg-transparent md:aria-pressed:bg-surface md:aria-pressed:text-fg-strong md:aria-pressed:shadow-raised"
              >
                {t(`views.${id}`)}
                <span className="tabular-nums opacity-80">{format.number(count)}</span>
              </button>
            ))}
          </div>
          <div className="relative xl:ms-auto xl:w-72 xl:min-w-0">
            <Search
              aria-hidden="true"
              className="pointer-events-none absolute inset-y-0 start-3 my-auto size-4 text-fg-muted"
            />
            <Input
              type="search"
              aria-label={t("toolbar.search")}
              placeholder={t("toolbar.searchPlaceholder")}
              className="ps-9"
            />
          </div>
        </div>

        <DataTable
          caption={t("table.caption")}
          columns={columns}
          data={fixtureAccounts}
          getRowId={(account) => account.id}
          renderCard={(account) => (
            <>
              <span className="flex items-center gap-3">
                <Monogram name={account.name} size="md" />
                <span className="flex min-w-0 flex-1 flex-col">
                  <a
                    href={`#${account.id}`}
                    className="truncate font-semibold text-fg-strong hover:underline"
                  >
                    <bdi>{account.name}</bdi>
                  </a>
                  <span className="truncate text-sm text-fg-muted">
                    {t("card.meta", { city: t(`city.${account.city}`), rep: account.rep })}
                  </span>
                </span>
              </span>
              <span className="flex items-center justify-between gap-3 border-t border-dashed border-border pt-(--alias-card-gap)">
                <StatusBadge status={account.status} />
                <span className="flex flex-col items-end text-end">
                  <span className="text-base font-bold text-fg-strong">
                    <Revenue account={account} />
                  </span>
                  <span className="text-xs text-fg-muted">{format.date(account.lastActivity)}</span>
                </span>
              </span>
            </>
          )}
        />

        <Pagination page={page} pageCount={27} total={214} pageSize={8} onPageChange={setPage} />
      </div>
    </AppShell>
  );
}
