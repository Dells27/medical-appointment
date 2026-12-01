"use client";

import { useState } from "react";
import Link from "next/link";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { ChevronRight, Search, Users } from "lucide-react";
import { getMyPatients } from "@/lib/api/appointments";
import { useDebouncedValue } from "@/hooks/use-debounced-value";
import { formatDate, formatTime, initials } from "@/lib/format";
import { Input } from "@/components/ui/input";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import PageHeader from "@/components/shared/PageHeader";
import PaginationBar from "@/components/shared/PaginationBar";
import { EmptyState, ErrorState, LoadingState } from "@/components/shared/QueryState";

export default function DoctorPatientsPage() {
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const term = useDebouncedValue(search.trim());

  // Search (name or email), ordering and paging happen on the server
  const { data, isLoading, error } = useQuery({
    queryKey: ["my-patients", term, page],
    queryFn: () => getMyPatients({ search: term, page }),
    placeholderData: keepPreviousData,
  });
  const visible = data?.items ?? [];

  return (
    <>
      <PageHeader
        title="Patients"
        description="Everyone who has booked with you. Open a patient to see their history and documents."
      />

      <div className="relative max-w-sm">
        <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" />
        <Input
          className="pl-9"
          placeholder="Search by name or email"
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1); // a new search starts on page 1
          }}
          aria-label="Search patients"
        />
      </div>

      {isLoading && <LoadingState label="Loading patients..." />}
      {error && <ErrorState message={error.message} />}
      {data && visible.length === 0 && (
        term ? (
          <EmptyState icon={Users} title="No patients match your search" />
        ) : (
          <EmptyState icon={Users} title="No patients yet" description="Patients appear here once they book with you." />
        )
      )}

      {visible.length > 0 && (
        <div className="overflow-x-auto rounded-lg border">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>Patient</TableHead>
                <TableHead className="text-right">Visits</TableHead>
                <TableHead>Last visit</TableHead>
                <TableHead>Next appointment</TableHead>
                <TableHead className="w-8" />
              </TableRow>
            </TableHeader>
            <TableBody>
              {visible.map((p) => (
                <TableRow key={p.patientId} className="cursor-pointer">
                  <TableCell>
                    <Link href={`/doctor/patients/${p.patientId}`} className="flex items-center gap-3">
                      <span className="flex size-9 shrink-0 items-center justify-center rounded-full bg-primary/10 text-xs font-medium text-primary">
                        {initials(p.patientName)}
                      </span>
                      <span className="min-w-0">
                        <span className="block truncate font-medium">{p.patientName ?? "Patient"}</span>
                        <span className="block truncate text-xs text-muted-foreground">{p.patientEmail}</span>
                      </span>
                    </Link>
                  </TableCell>
                  <TableCell className="text-right tabular-nums">{p.completedVisits}</TableCell>
                  <TableCell>{p.lastVisit ? formatDate(p.lastVisit) : "—"}</TableCell>
                  <TableCell>
                    {p.nextAppointmentDate
                      ? `${formatDate(p.nextAppointmentDate)} · ${formatTime(p.nextAppointmentTime!)}`
                      : "—"}
                  </TableCell>
                  <TableCell>
                    <Link href={`/doctor/patients/${p.patientId}`} aria-label={`Open ${p.patientName ?? "patient"}`}>
                      <ChevronRight className="size-4 text-muted-foreground" />
                    </Link>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}

      <PaginationBar data={data} page={page} onPageChange={setPage} />
    </>
  );
}
