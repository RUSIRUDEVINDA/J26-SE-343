"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import {
  ArrowRight,
  Calendar,
  MapPin,
  Ruler,
  Star,
} from "lucide-react";
import { ApiClientError } from "@/lib/apiClient";
import { Button } from "@/shared/components/Button";
import { EmptyState } from "@/shared/components/EmptyState";
import {
  ApiErrorPanel,
  userFacingApiError,
} from "@/shared/components/ApiErrorPanel";
import { ErrorMessage } from "@/shared/components/ErrorMessage";
import { LoadingState } from "@/shared/components/LoadingState";
import { PageHeading } from "@/shared/components/PageLayout";
import {
  listShortlist,
  removeParcelFromShortlist,
} from "@/modules/component-01-land-intelligence/services/citizenWorkspaceApi";
import type { ParcelShortlistItem } from "@/modules/component-01-land-intelligence/types/landIntelligence";
import { formatParcelAreaHectares } from "@/modules/component-01-land-intelligence/utils/formatters";
import styles from "./Shortlist.module.css";

type SortMode = "saved-desc" | "area-desc" | "district-asc";

function formatShortDate(iso: string | null | undefined): string {
  if (!iso) {
    return "—";
  }
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) {
    return "—";
  }
  return date.toLocaleDateString(undefined, {
    year: "numeric",
    month: "short",
    day: "numeric",
  });
}

function normalizeSearchQuery(query: string): string {
  return query.trim().replace(/\s+/g, "").toLowerCase();
}

function matchesSearch(item: ParcelShortlistItem, query: string): boolean {
  const normalized = normalizeSearchQuery(query);
  if (!normalized) {
    return true;
  }
  const cadastral = (item.cadastralNumber ?? "")
    .replace(/\s+/g, "")
    .toLowerCase();
  if (cadastral.includes(normalized)) {
    return true;
  }
  const district = (item.district ?? "").toLowerCase();
  if (district.includes(normalized)) {
    return true;
  }
  return item.landParcelId.replace(/-/g, "").toLowerCase().includes(normalized);
}

function sortItems(
  rows: ParcelShortlistItem[],
  mode: SortMode,
): ParcelShortlistItem[] {
  return [...rows].sort((a, b) => {
    if (mode === "area-desc") {
      const aa = a.areaHectares ?? -1;
      const ab = b.areaHectares ?? -1;
      if (ab !== aa) {
        return ab - aa;
      }
    }
    if (mode === "district-asc") {
      const da = (a.district ?? "zzz").localeCompare(b.district ?? "zzz");
      if (da !== 0) {
        return da;
      }
    }
    const ta = new Date(a.savedAtUtc).getTime();
    const tb = new Date(b.savedAtUtc).getTime();
    return tb - ta;
  });
}

function totalAreaHectares(items: ParcelShortlistItem[]): number | null {
  const withArea = items.filter((i) => i.areaHectares != null);
  if (withArea.length === 0) {
    return null;
  }
  return withArea.reduce((sum, i) => sum + (i.areaHectares ?? 0), 0);
}

function latestSavedAt(items: ParcelShortlistItem[]): string | null {
  let latest: number | null = null;
  for (const item of items) {
    const t = new Date(item.savedAtUtc).getTime();
    if (!Number.isNaN(t) && (latest === null || t > latest)) {
      latest = t;
    }
  }
  return latest != null ? new Date(latest).toISOString() : null;
}

export default function ShortlistPage() {
  const [items, setItems] = useState<ParcelShortlistItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiClientError | null>(null);
  const [actionError, setActionError] = useState<ApiClientError | null>(null);
  const [searchQuery, setSearchQuery] = useState("");
  const [sortMode, setSortMode] = useState<SortMode>("saved-desc");
  const [removingId, setRemovingId] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    listShortlist()
      .then((rows) => {
        if (!cancelled) {
          setItems(rows);
          setError(null);
        }
      })
      .catch((err) => {
        if (!cancelled) {
          if (err instanceof ApiClientError) {
            setError(err);
          } else {
            setError(
              new ApiClientError({
                status: 0,
                title: "Unable to load",
                detail: "Unable to load shortlist. Please try again later.",
              }),
            );
          }
        }
      })
      .finally(() => {
        if (!cancelled) {
          setLoading(false);
        }
      });
    return () => {
      cancelled = true;
    };
  }, []);

  const visibleItems = useMemo(() => {
    const filtered = items.filter((item) => matchesSearch(item, searchQuery));
    return sortItems(filtered, sortMode);
  }, [items, searchQuery, sortMode]);

  const areaTotal = useMemo(() => totalAreaHectares(items), [items]);
  const lastSaved = useMemo(() => latestSavedAt(items), [items]);

  function loadShortlist() {
    setLoading(true);
    setError(null);
    return listShortlist()
      .then((rows) => {
        setItems(rows);
      })
      .catch((err) => {
        if (err instanceof ApiClientError) {
          setError(err);
        } else {
          setError(
            new ApiClientError({
              status: 0,
              title: "Unable to load",
              detail: "Unable to load shortlist. Please try again later.",
            }),
          );
        }
      })
      .finally(() => {
        setLoading(false);
      });
  }

  async function handleRemove(id: string) {
    setRemovingId(id);
    setActionError(null);
    try {
      await removeParcelFromShortlist(id);
      setItems((prev) => prev.filter((item) => item.landParcelId !== id));
    } catch (err) {
      if (err instanceof ApiClientError) {
        setActionError(err);
      } else {
        setActionError(
          new ApiClientError({
            status: 0,
            title: "Unable to remove",
            detail: "Could not remove this parcel. Please try again.",
          }),
        );
      }
    } finally {
      setRemovingId(null);
    }
  }

  return (
    <div className={styles.workspace}>
      <PageHeading
        title="Saved parcels"
        subtitle="Compare shortlisted land, review parcel intelligence, and submit preliminary lease interest when you are ready."
      />

      {loading ? <LoadingState message="Loading shortlist…" /> : null}
      {error ? (
        <ApiErrorPanel error={error} onRetry={() => void loadShortlist()} />
      ) : null}
      {actionError ? (
        <ErrorMessage
          title={userFacingApiError(actionError).title}
          message={userFacingApiError(actionError).message}
        />
      ) : null}

      {!loading && !error && items.length === 0 ? (
        <EmptyState
          title="No saved parcels"
          description="Save parcels from recommendation results or parcel intelligence to build a shortlist for comparison."
          action={
            <Button href="/land-intelligence/find-suitable-land" variant="primary">
              Find suitable land
            </Button>
          }
        />
      ) : null}

      {!loading && !error && items.length > 0 ? (
        <>
          <section className={styles.summaryGrid} aria-label="Shortlist summary">
            <article className={styles.summaryCard}>
              <p className={styles.summaryLabel}>Saved parcels</p>
              <p className={styles.summaryValue}>{items.length}</p>
              <p className={styles.summaryHint}>Ready for comparison</p>
            </article>
            <article className={styles.summaryCard}>
              <p className={styles.summaryLabel}>Combined area</p>
              <p className={styles.summaryValue}>
                {areaTotal != null ? formatParcelAreaHectares(areaTotal) : "—"}
              </p>
              <p className={styles.summaryHint}>Where area is available</p>
            </article>
            <article className={styles.summaryCard}>
              <p className={styles.summaryLabel}>Last saved</p>
              <p className={styles.summaryValue} style={{ fontSize: "1.05rem" }}>
                {formatShortDate(lastSaved)}
              </p>
              <p className={styles.summaryHint}>Most recent addition</p>
            </article>
          </section>

          <section className={styles.toolbar} aria-label="Filter and sort">
            <div className={styles.searchField}>
              <label className={styles.searchLabel} htmlFor="shortlist-search">
                Search
              </label>
              <input
                id="shortlist-search"
                type="search"
                className={styles.searchInput}
                placeholder="Cadastral number, district, or parcel id"
                value={searchQuery}
                onChange={(event) => setSearchQuery(event.target.value)}
                autoComplete="off"
              />
            </div>
            <div className={styles.sortField}>
              <label className={styles.sortLabel} htmlFor="shortlist-sort">
                Sort by
              </label>
              <select
                id="shortlist-sort"
                className={styles.sortSelect}
                value={sortMode}
                onChange={(event) =>
                  setSortMode(event.target.value as SortMode)
                }
              >
                <option value="saved-desc">Recently saved</option>
                <option value="area-desc">Largest area</option>
                <option value="district-asc">District (A–Z)</option>
              </select>
            </div>
          </section>

          <section className={styles.listPanel} aria-labelledby="shortlist-list-title">
            <header className={styles.listHeader}>
              <h2 id="shortlist-list-title" className={styles.listTitle}>
                Your shortlist
              </h2>
              <p className={styles.listSummary}>
                {visibleItems.length === items.length
                  ? `Showing all ${items.length} parcel${items.length === 1 ? "" : "s"}`
                  : `Showing ${visibleItems.length} of ${items.length} parcels`}
              </p>
            </header>

            {visibleItems.length === 0 ? (
              <p className={styles.noResults}>
                No parcels match your search. Try a different cadastral number or
                district.
              </p>
            ) : (
              <ul className={styles.list}>
                {visibleItems.map((item) => {
                  const label = item.cadastralNumber ?? item.landParcelId;
                  const parcelHref = `/land-intelligence/parcels/${item.landParcelId}`;
                  const isRemoving = removingId === item.landParcelId;

                  return (
                    <li key={item.landParcelId} className={styles.row}>
                      <div className={styles.rowMain}>
                        <span className={styles.rowIcon} aria-hidden>
                          <Star size={18} strokeWidth={2.25} />
                        </span>
                        <div>
                          <h3 className={styles.parcelId}>
                            <Link
                              href={parcelHref}
                              className={styles.parcelIdLink}
                            >
                              {label}
                            </Link>
                          </h3>
                          <div className={styles.rowMeta}>
                            <span className={styles.metaItem}>
                              <MapPin
                                size={14}
                                className={styles.metaIcon}
                                aria-hidden
                              />
                              <span>
                                District{" "}
                                <strong>
                                  {item.district?.trim() || "Unknown"}
                                </strong>
                              </span>
                            </span>
                            <span className={styles.metaItem}>
                              <Ruler
                                size={14}
                                className={styles.metaIcon}
                                aria-hidden
                              />
                              <span>
                                Area{" "}
                                <strong>
                                  {formatParcelAreaHectares(item.areaHectares)}
                                </strong>
                              </span>
                            </span>
                            <span className={styles.metaItem}>
                              <Calendar
                                size={14}
                                className={styles.metaIcon}
                                aria-hidden
                              />
                              <span>
                                Saved{" "}
                                <strong>{formatShortDate(item.savedAtUtc)}</strong>
                              </span>
                            </span>
                          </div>
                        </div>
                      </div>
                      <div className={styles.rowActions}>
                        <Button href={parcelHref} variant="secondary">
                          Parcel intelligence
                        </Button>
                        <Button
                          href={`/land-intelligence/parcels/${item.landParcelId}/lease-interest`}
                          variant="primary"
                        >
                          Express preliminary interest
                        </Button>
                        <Button
                          type="button"
                          variant="secondary"
                          className={styles.removeAction}
                          disabled={isRemoving}
                          onClick={() => void handleRemove(item.landParcelId)}
                        >
                          {isRemoving ? "Removing…" : "Remove"}
                        </Button>
                      </div>
                    </li>
                  );
                })}
              </ul>
            )}
          </section>

          <footer className={styles.footerNav}>
            <p className={styles.footerText}>
              <strong>Next step:</strong> After you express preliminary interest, track
              officer review and decisions under your submitted requests.
            </p>
            <Button
              href="/land-intelligence/my-requests"
              variant="secondary"
            >
              My preliminary interest requests
              <ArrowRight size={16} style={{ marginLeft: "0.35rem" }} aria-hidden />
            </Button>
          </footer>
        </>
      ) : null}
    </div>
  );
}