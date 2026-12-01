"use client";

import { useState } from "react";
import Link from "next/link";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { CalendarX } from "lucide-react";
import { getMyAppointmentCounts, getMyAppointments } from "@/lib/api/appointments";
import { useDoctorDirectory } from "@/hooks/use-doctor-directory";
import type { PatientScope } from "@/types/appointment";
import { buttonVariants } from "@/components/ui/button";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import PageHeader from "@/components/shared/PageHeader";
import PaginationBar from "@/components/shared/PaginationBar";
import PatientAppointmentCard from "@/components/shared/PatientAppointmentCard";
import { EmptyState, ErrorState, LoadingState } from "@/components/shared/QueryState";

const TABS: { value: PatientScope; label: string; empty: string }[] = [
  { value: "upcoming", label: "Upcoming", empty: "No upcoming appointments" },
  { value: "history", label: "Past & cancelled", empty: "Nothing here yet" },
];

export default function MyAppointmentsPage() {
  // Tab badges come from one small counts request; each tab loads its own pages
  const { data: counts } = useQuery({
    queryKey: ["appointments", "counts"],
    queryFn: getMyAppointmentCounts,
  });

  return (
    <>
      <PageHeader
        title="My appointments"
        actions={
          <Link href="/patient/doctors" className={buttonVariants()}>
            Book an appointment
          </Link>
        }
      />

      <Tabs defaultValue="upcoming">
        <TabsList>
          {TABS.map((t) => (
            <TabsTrigger key={t.value} value={t.value}>
              {t.label}
              {counts && ` (${counts[t.value]})`}
            </TabsTrigger>
          ))}
        </TabsList>

        {TABS.map((t) => (
          <TabsContent key={t.value} value={t.value} className="space-y-3 pt-4">
            <AppointmentList scope={t.value} emptyTitle={t.empty} />
          </TabsContent>
        ))}
      </Tabs>
    </>
  );
}

function AppointmentList({ scope, emptyTitle }: { scope: PatientScope; emptyTitle: string }) {
  const [page, setPage] = useState(1);
  const findDoctor = useDoctorDirectory();

  const { data, isLoading, error } = useQuery({
    queryKey: ["appointments", "list", scope, page],
    queryFn: () => getMyAppointments({ scope, page }),
    placeholderData: keepPreviousData, // keep the current page visible while the next one loads
  });

  if (isLoading) return <LoadingState label="Loading appointments..." />;
  if (error) return <ErrorState message={error.message} />;
  if (!data?.items.length) return <EmptyState icon={CalendarX} title={emptyTitle} />;

  return (
    <>
      {data.items.map((a) => (
        <PatientAppointmentCard
          key={a.id}
          appointment={a}
          doctor={findDoctor(a.doctorId)}
          allowCancel={scope === "upcoming"}
        />
      ))}
      <PaginationBar data={data} page={page} onPageChange={setPage} />
    </>
  );
}
