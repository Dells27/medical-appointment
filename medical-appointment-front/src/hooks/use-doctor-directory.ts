"use client";

import { useQuery } from "@tanstack/react-query";
import { getPublicDoctors } from "@/lib/api/doctors";

// The full list of active doctors, downloaded once and shared by every screen.
// Searching and filtering happen in memory on top of it (see lib/doctor-filter.ts).
export function usePublicDoctors() {
  return useQuery({
    queryKey: ["public-doctors"],
    queryFn: () => getPublicDoctors(),
    staleTime: 5 * 60 * 1000,
  });
}

// Appointments and records store the doctor's user id; this resolves it to name/specialty.
export function useDoctorDirectory() {
  const { data: doctors } = usePublicDoctors();

  return function findDoctor(userId: string) {
    return doctors?.find((d) => d.userId === userId);
  };
}
