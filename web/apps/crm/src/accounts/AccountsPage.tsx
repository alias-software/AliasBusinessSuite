import { accountSearchError, defaultPageSize, permissions, type Account } from "@alias/api-client";
import { isolateText, useFormatters, useTranslation } from "@alias/i18n";
import {
  Badge,
  Button,
  DataTable,
  EmptyState,
  ErrorState,
  Input,
  Monogram,
  PageHeader,
  Pagination,
  PermissionDenied,
  useToast,
  type DataTableColumn,
  focusMainContent,
  type FieldError,
} from "@alias/ui";
import { CircleAlert, Plus, Search, SearchX, Sparkles, Users } from "lucide-react";
import { useEffect, useId, useMemo, useRef, useState } from "react";
import { toFieldError } from "../messages";
import { useResource } from "../data/useResource";
import { useSteadyHeight } from "../data/useSteadyHeight";
import { useErrorDescription } from "../problems";
import { Link } from "../Router";
import { paths, useRouter } from "../routes";
import { useSession } from "../session/session-context";
import { AccountName, EmptyValue, Identifier, SourceBadge } from "./AccountBits";
import { AccountCreateDrawer } from "./AccountCreateDrawer";
import { AccountDetailDrawer } from "./AccountDetailDrawer";
import { useCountryName } from "./country";
import { inputDirection } from "./direction";

const searchDelayMs = 300;
/** The server reads the page as a 32-bit integer; it would refuse a larger number, so the page falls back to 1. */
const maxServerPage = 2_147_483_647;

function pageOf(value: string | null): number {
  // Digits only (no "1e1", "+2", " 3", review nit); anything else is page 1.
  if (value === null || !/^\d+$/.test(value)) return 1;
  const page = Number(value);
  return page >= 1 && page <= maxServerPage ? page : 1;
}

function listUrl(search: string, page: number): string {
  const params = new URLSearchParams();
  if (search) params.set("search", search);
  if (page > 1) params.set("page", String(page));
  const query = params.toString();
  return query ? `${paths.accounts}?${query}` : paths.accounts;
}

/**
 * Accounts screens (M1 §1.3): the list of the active company with search (name or code), server paging and
 * every state of AT-M1-13; the create sheet on `/accounts/new` and the record on `/accounts/{id}`, over the
 * list. Permissions decide what is offered; the server checks them again on every request.
 */
export function AccountsPage() {
  const { t } = useTranslation("crm");
  const { route } = useRouter();
  const { can, activeCompany } = useSession();
  const companyName = isolateText(activeCompany?.companyName ?? "");

  useEffect(() => {
    document.title = t("accounts.documentTitle");
  }, [t]);

  if (!can(permissions.accountsRead)) {
    return (
      <Denied
        description={t("accounts.denied.list", { company: companyName })}
        withBackLink={false}
      />
    );
  }
  // Direct visit of the create route without the permission (AT-M1-13).
  if (route.name === "account-new" && !can(permissions.accountsCreate)) {
    return <Denied description={t("accounts.denied.create", { company: companyName })} />;
  }
  return <AccountsList />;
}

function Denied({
  description,
  withBackLink = true,
}: {
  readonly description: string;
  readonly withBackLink?: boolean;
}) {
  const { t } = useTranslation("crm");
  return (
    <>
      <PageHeader title={t("accounts.title")} />
      <PermissionDenied
        description={description}
        action={
          withBackLink ? (
            <Button asChild variant="secondary">
              {/* The link goes with this view. */}
              <Link to={paths.accounts} onClick={() => focusMainContent()}>
                {t("accounts.denied.back")}
              </Link>
            </Button>
          ) : undefined
        }
      />
    </>
  );
}

/** The message of a search that is not sent, under the field (same look as the errors of `Field`). */
function SearchFieldError({ error }: { readonly error: FieldError }) {
  const { t } = useTranslation("common");
  return (
    <p className="flex items-start gap-1.5 text-sm font-medium text-danger-fg">
      <CircleAlert aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
      {t(error.key, { ...error.values })}
    </p>
  );
}

function AccountsList() {
  const { t } = useTranslation(["crm", "ui", "common"]);
  const errorDescription = useErrorDescription();
  const format = useFormatters();
  const country = useCountryName();
  const toast = useToast();
  const { route, query, navigate } = useRouter();
  const { api, can } = useSession();
  const canCreate = can(permissions.accountsCreate);

  const urlSearch = (query.get("search") ?? "").trim();
  // A search that is too long is never sent (an old link): the field says why, over the unfiltered list.
  const search = accountSearchError(urlSearch) ? "" : urlSearch;
  const page = pageOf(query.get("page"));
  const { state, reload } = useResource(`accounts:${search}:${String(page)}`, (signal) =>
    api.listAccounts({ search, page, pageSize: defaultPageSize }, { signal }),
  );
  // The server refused the search itself (a character, the length): said on the field and in place of the list.
  const refusal =
    state.status === "error" && state.error.kind === "validation"
      ? state.error.fieldErrors.find((fieldError) => fieldError.field === "search")
      : undefined;
  const searchError = refusal ? toFieldError(refusal) : undefined;
  const searchErrorId = useId();
  const lengthErrorId = useId();
  const searchRef = useRef<HTMLInputElement>(null);
  const [justCreated, setJustCreated] = useState<Account | undefined>();

  // Search field: follows the URL (back/forward), updates it after a short pause or on Enter.
  const [term, setTerm] = useState(urlSearch);
  const [shownSearch, setShownSearch] = useState(urlSearch);
  if (shownSearch !== urlSearch) {
    setShownSearch(urlSearch);
    setTerm(urlSearch);
  }
  const lengthError = accountSearchError(term);
  const tooLong = lengthError !== undefined;
  useEffect(() => {
    if (tooLong || term.trim() === urlSearch) return undefined;
    const timer = setTimeout(() => {
      navigate(listUrl(term.trim(), 1), { replace: true });
    }, searchDelayMs);
    return () => {
      clearTimeout(timer);
    };
  }, [term, tooLong, urlSearch, navigate]);

  const listSuffix = useMemo(() => {
    const value = query.toString();
    return value ? `?${value}` : "";
  }, [query]);
  const backToList = () => {
    navigate(`${paths.accounts}${listSuffix}`);
  };

  const columns = useMemo<readonly DataTableColumn<Account>[]>(
    () => [
      {
        id: "account",
        header: t("accounts.table.account"),
        primary: true,
        cell: (account) => (
          <span className="flex max-w-(--alias-table-name-max-width) min-w-0 items-center gap-3">
            <Monogram name={account.name} tone={account.id === justCreated?.id ? "ink" : "sand"} />
            <span className="flex min-w-0 flex-col">
              <span className="flex min-w-0 items-center gap-2">
                <Link
                  to={`${paths.account(account.id)}${listSuffix}`}
                  className="min-w-0 font-semibold text-fg hover:text-fg-link-hover hover:underline"
                >
                  <AccountName name={account.name} />
                </Link>
                {account.id === justCreated?.id ? (
                  <Badge tone="success" icon={Sparkles}>
                    {t("accounts.justCreated")}
                  </Badge>
                ) : null}
              </span>
              {account.code ? (
                <span className="truncate text-xs text-fg-muted in-data-[density=compact]:hidden">
                  <Identifier value={account.code} />
                </span>
              ) : null}
            </span>
          </span>
        ),
      },
      {
        id: "ice",
        header: t("accounts.table.ice"),
        hideBelow: "xl",
        cell: (account) => <Identifier value={account.ice} />,
      },
      {
        id: "city",
        header: t("accounts.table.city"),
        cell: (account) => (
          <span className="whitespace-nowrap">
            {account.city === null ? <EmptyValue /> : <bdi>{account.city}</bdi>}
          </span>
        ),
      },
      {
        id: "country",
        header: t("accounts.table.country"),
        hideBelow: "lg",
        cell: (account) => (
          <span className="whitespace-nowrap">{country(account.countryCode)}</span>
        ),
      },
      {
        id: "source",
        header: t("accounts.table.source"),
        cell: (account) => <SourceBadge source={account.source} />,
      },
      {
        id: "created",
        header: t("accounts.table.created"),
        hideBelow: "wide",
        cell: (account) => (
          <span className="whitespace-nowrap text-fg-muted">{format.date(account.createdAt)}</span>
        ),
      },
    ],
    [t, format, country, justCreated, listSuffix],
  );

  const items = state.status === "success" ? state.data.items : [];
  // The account just created stays visible at the top of the first page, wherever the sort puts it.
  const rows =
    justCreated && !search && page === 1
      ? [justCreated, ...items.filter((account) => account.id !== justCreated.id)]
      : items;
  const total = state.status === "success" ? state.data.totalCount : undefined;
  // While the next count is unknown, the last one keeps its place in the header (not shown).
  const [lastTotal, setLastTotal] = useState(total);
  if (total !== undefined && total !== lastTotal) setLastTotal(total);
  const pageCount = total === undefined ? 1 : Math.max(1, Math.ceil(total / defaultPageSize));
  // A page past the end (old link, accounts removed meanwhile): go to the last page instead of showing
  // "no accounts yet" (review L3). Shown as loading until the URL is replaced.
  const pastEnd =
    state.status === "success" && items.length === 0 && (total ?? 0) > 0 && page > pageCount;
  useEffect(() => {
    if (pastEnd) navigate(listUrl(search, pageCount), { replace: true });
  }, [pastEnd, search, pageCount, navigate]);

  const loading = state.status === "loading" || pastEnd;
  const listRef = useSteadyHeight<HTMLDivElement>(listUrl(search, page), loading);
  // The control that starts a load disappears with it: the focus goes to the list, which stays, so the next Tab
  // reaches its first row (or "Try again").
  const focusList = () => {
    listRef.current?.focus({ preventScroll: true });
  };
  // The page opened with the pagination, announced once it is there.
  const [openedPage, setOpenedPage] = useState<string | undefined>();

  const createButton = canCreate ? (
    <Button asChild>
      <Link to={`${paths.newAccount}${listSuffix}`}>
        <Plus aria-hidden="true" />
        {t("accounts.create.open")}
      </Link>
    </Button>
  ) : null;

  let content;
  if (state.status === "error") {
    const { error } = state;
    content =
      error.kind === "forbidden" ? (
        <PermissionDenied />
      ) : searchError ? (
        // No retry: the same search would be refused again.
        <div id={searchErrorId}>
          <ErrorState
            title={t("accounts.search.refused")}
            description={t(searchError.key, { ns: "common", ...searchError.values })}
          />
        </div>
      ) : (
        <ErrorState
          title={t("accounts.error.title")}
          onRetry={() => {
            reload();
            focusList();
          }}
          {...errorDescription(error)}
          {...(error.traceId ? { reference: error.traceId } : {})}
        />
      );
  } else {
    content = (
      <DataTable
        caption={t("accounts.table.caption")}
        columns={columns}
        data={rows}
        getRowId={(account) => account.id}
        loading={loading}
        empty={
          search ? (
            <EmptyState
              announce
              icon={SearchX}
              title={t("accounts.noResults.title", { search: isolateText(search) })}
              description={t("accounts.noResults.text")}
              action={
                <Button
                  variant="secondary"
                  onClick={() => {
                    navigate(paths.accounts, { replace: true });
                    // This button goes: back to the field, for the next search.
                    searchRef.current?.focus();
                  }}
                >
                  {t("accounts.noResults.clear")}
                </Button>
              }
            />
          ) : (
            <EmptyState
              icon={Users}
              title={t("accounts.empty.title")}
              description={t(canCreate ? "accounts.empty.text" : "accounts.empty.textReadOnly")}
              action={createButton}
            />
          )
        }
        renderCard={(account) => (
          <>
            <span className="flex items-center gap-3">
              <Monogram name={account.name} size="md" />
              <span className="flex min-w-0 flex-1 flex-col">
                <Link
                  to={`${paths.account(account.id)}${listSuffix}`}
                  className="max-w-full self-start font-semibold text-fg-strong hover:underline"
                >
                  {/* Wrapped, not cut: a phone has no tooltip, and large text leaves little room. */}
                  <bdi className="block wrap-anywhere">{account.name}</bdi>
                </Link>
                <span className="text-sm wrap-anywhere text-fg-muted">
                  {account.city
                    ? t("accounts.detail.place", {
                        city: isolateText(account.city),
                        country: country(account.countryCode),
                      })
                    : country(account.countryCode)}
                </span>
              </span>
            </span>
            <span className="flex flex-wrap items-center justify-between gap-2 border-t border-dashed border-border pt-(--alias-card-gap)">
              <span className="flex min-w-0 flex-wrap items-center gap-2">
                <SourceBadge source={account.source} />
                {account.id === justCreated?.id ? (
                  <Badge tone="success" icon={Sparkles}>
                    {t("accounts.justCreated")}
                  </Badge>
                ) : null}
              </span>
              {account.code ? (
                <span className="text-sm text-fg-muted">
                  <Identifier value={account.code} />
                </span>
              ) : null}
            </span>
          </>
        )}
      />
    );
  }

  return (
    <>
      <PageHeader
        title={t("accounts.title")}
        description={
          lastTotal === undefined
            ? undefined
            : t("accounts.count", { count: lastTotal, formatted: format.number(lastTotal) })
        }
        // The line keeps its place, so "New account" does not move under the finger on a phone (E2E-1).
        descriptionPending={total === undefined}
        actions={createButton}
      />
      <div className="flex flex-col gap-4">
        <form
          role="search"
          aria-label={t("accounts.search.label")}
          onSubmit={(event) => {
            event.preventDefault();
            if (tooLong) return;
            navigate(listUrl(term.trim(), 1), { replace: true });
          }}
          className="flex flex-col gap-1.5 md:max-w-sm"
        >
          <div className="relative">
            <Search
              aria-hidden="true"
              className="pointer-events-none absolute inset-y-0 start-3 my-auto size-4 text-fg-muted"
            />
            <Input
              ref={searchRef}
              type="search"
              aria-label={t("accounts.search.label")}
              placeholder={t("accounts.search.placeholder")}
              value={term}
              {...inputDirection(term)}
              onChange={(event) => {
                setTerm(event.target.value);
              }}
              // The text as shown was refused; an edit is a new search.
              {...(lengthError
                ? { "aria-invalid": true, "aria-describedby": lengthErrorId }
                : searchError && term.trim() === search
                  ? { "aria-invalid": true, "aria-describedby": searchErrorId }
                  : {})}
              // Both sides: the icon follows the page, the padding and the browser's clear button follow the text.
              className="px-9"
            />
          </div>
          {lengthError ? (
            <div id={lengthErrorId} role="alert">
              <SearchFieldError error={toFieldError(lengthError)} />
            </div>
          ) : null}
        </form>

        <div
          ref={listRef}
          role="group"
          aria-label={t("accounts.table.caption")}
          tabIndex={-1}
          className="flex flex-col gap-4 rounded-container"
        >
          {content}

          {state.status === "success" && pageCount > 1 ? (
            <Pagination
              page={page}
              pageCount={pageCount}
              total={total ?? 0}
              pageSize={defaultPageSize}
              announce={openedPage === listUrl(search, page)}
              onPageChange={(next) => {
                const url = listUrl(search, next);
                setOpenedPage(url);
                // First the address: the browser stores the scroll position of the page being left, for "Back".
                navigate(url);
                document.documentElement.scrollTop = 0;
                focusList();
              }}
            />
          ) : null}
        </div>
      </div>

      {route.name === "account-new" ? (
        <AccountCreateDrawer
          onClose={backToList}
          onCreated={(account, { closed }) => {
            setJustCreated(account);
            setOpenedPage(undefined);
            // Closed while the create was in flight: the user may be elsewhere now, or in a new create sheet with a
            // new draft; stay there (review nit, N3).
            if (!closed) navigate(paths.accounts);
            reload();
            toast.show({
              tone: "success",
              title: t("accounts.create.created", { name: isolateText(account.name) }),
            });
          }}
        />
      ) : null}
      {route.name === "account" ? (
        <AccountDetailDrawer key={route.id} id={route.id} onClose={backToList} />
      ) : null}
    </>
  );
}
