"use client";

import { useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { CalendarX, Search } from "lucide-react";
import { getMySchedule, getMyScheduleCounts } from "@/lib/api/appointments";
import { useDebouncedValue } from "@/hooks/use-debounced-value";
import type { DoctorScope } from "@/types/appointment";
import { Input } from "@/components/ui/input";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import PageHeader from "@/components/shared/PageHeader";
import DoctorAppointmentCard from "@/components/shared/DoctorAppointmentCard";
import PaginationBar from "@/components/shared/PaginationBar";
import { EmptyState, ErrorState, LoadingState } from "@/components/shared/QueryState";

// Same rules as before, now applied by the server (see AppointmentListScope):
// "past" also holds active appointments whose day has passed — they still need
// to be completed (or cancelled).
const TABS: { value: DoctorScope; label: string }[] = [
  { value: "pending", label: "Pending confirmation" },
  { value: "upcoming", label: "Upcoming" },
  { value: "past", label: "Past" },
  { value: "cancelled", label: "Cancelled" },
];

export default function DoctorAppointmentsPage() {
  const [search, setSearch] = useState("");
  const term = useDebouncedValue(search.trim());
  const [tab, setTab] = useState<DoctorScope | null>(null);

  const { data: counts, isLoading, error } = useQuery({
    queryKey: ["schedule", "counts", term],
    queryFn: () => getMyScheduleCounts(term),
    placeholderData: keepPreviousData,
  });

  // Until the doctor picks a tab, open "pending" when something waits for confirmation
  const activeTab = tab ?? (counts && counts.pending > 0 ? "pending" : "upcoming");

  return (
    <>
      <PageHeader
        title="My appointments"
        description="Confirm, reschedule, complete and document your appointments."
      />

      <div className="relative max-w-sm">
        <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" />
        <Input
          className="pl-9"
          placeholder="Search by patient"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          aria-label="Search by patient"
        />
      </div>

      {isLoading && <LoadingState label="Loading appointments..." />}
      {error && <ErrorState message={error.message} />}

      {counts && (
        <Tabs value={activeTab} onValueChange={(value) => setTab(value as DoctorScope)}>
          <TabsList className="flex-wrap">
            {TABS.map((t) => (
              <TabsTrigger key={t.value} value={t.value}>
                {t.label} ({counts[t.value]})
              </TabsTrigger>
            ))}
          </TabsList>
          {TABS.map((t) => (
            <TabsContent key={t.value} value={t.value} className="space-y-3 pt-4">
              {/* key: a new search starts again on page 1 */}
              <ScheduleList key={term} scope={t.value} search={term} />
            </TabsContent>
          ))}
        </Tabs>
      )}
    </>
  );
}

function ScheduleList({ scope, search }: { scope: DoctorScope; search: string }) {
  const [page, setPage] = useState(1);

  const { data, isLoading, error } = useQuery({
    queryKey: ["schedule", "list", scope, search, page],
    queryFn: () => getMySchedule({ scope, search, page }),
    placeholderData: keepPreviousData,
  });

  if (isLoading) return <LoadingState label="Loading appointments..." />;
  if (error) return <ErrorState message={error.message} />;
  if (!data?.items.length) return <EmptyState icon={CalendarX} title="No appointments" />;

  return (
    <>
      {data.items.map((a) => (
        <DoctorAppointmentCard key={a.id} appointment={a} />
      ))}
      <PaginationBar data={data} page={page} onPageChange={setPage} />
    </>
  );
}
