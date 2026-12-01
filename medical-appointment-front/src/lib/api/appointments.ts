import { apiGet, apiPost, apiPut, withQuery } from "./client";
import { todayKey } from "@/lib/format";
import type { Paged, PageParams } from "@/types/paging";
import type {
  Appointment,
  AppointmentCounts,
  AvailableSlots,
  DoctorScope,
  PatientScope,
  CreateAppointmentInput,
  DoctorPatient,
  DoctorStats,
  RescheduleAppointmentInput,
} from "@/types/appointment";

// ---------- Booking ----------

export function getAvailableSlots(doctorId: string, date: string) {
  return apiGet<AvailableSlots>(
    `/api/appointments/available-slots?doctorId=${doctorId}&date=${date}`,
  );
}

export function createAppointment(input: CreateAppointmentInput) {
  return apiPost<Appointment>("/api/appointments", input);
}

// ---------- Reading (paginated) ----------
// "today" is sent from the browser so the split between upcoming and past
// matches the user's own calendar date.

export function getMyAppointments({ scope, page, pageSize }: PageParams & { scope: PatientScope }) {
  return apiGet<Paged<Appointment>>(
    withQuery("/api/appointments/my-appointments", { scope, today: todayKey(), page, pageSize }),
  );
}

export function getMyAppointmentCounts() {
  return apiGet<AppointmentCounts>(
    withQuery("/api/appointments/my-appointments/counts", { today: todayKey() }),
  );
}

export function getMySchedule({
  scope,
  search,
  page,
  pageSize,
}: PageParams & { scope: DoctorScope; search?: string }) {
  return apiGet<Paged<Appointment>>(
    withQuery("/api/appointments/my-schedule", { scope, search, today: todayKey(), page, pageSize }),
  );
}

export function getMyScheduleCounts(search?: string) {
  return apiGet<AppointmentCounts>(
    withQuery("/api/appointments/my-schedule/counts", { search, today: todayKey() }),
  );
}

/** Every appointment between two "YYYY-MM-DD" dates (inclusive, max 62 days) — not paginated */
export function getScheduleRange(from: string, to: string) {
  return apiGet<Appointment[]>(withQuery("/api/appointments/my-schedule/range", { from, to }));
}

// ---------- State changes ----------

export function cancelAppointment(id: string, reason: string) {
  return apiPut<Appointment>(`/api/appointments/${id}/cancel`, { reason });
}

export function confirmAppointment(id: string) {
  return apiPut<Appointment>(`/api/appointments/${id}/confirm`);
}

export function rescheduleAppointment(id: string, input: RescheduleAppointmentInput) {
  return apiPut<Appointment>(`/api/appointments/${id}/reschedule`, input);
}

export function completeAppointment(id: string) {
  return apiPut<Appointment>(`/api/appointments/${id}/complete`);
}

// ---------- Doctor: patients and statistics ----------

export function getMyPatients({ search, page, pageSize }: PageParams & { search?: string }) {
  return apiGet<Paged<DoctorPatient>>(
    withQuery("/api/appointments/my-patients", { search, page, pageSize }),
  );
}

export function getAppointmentsWithPatient(patientId: string, { page, pageSize }: PageParams) {
  return apiGet<Paged<Appointment>>(
    withQuery(`/api/appointments/my-patients/${patientId}/appointments`, { page, pageSize }),
  );
}

export function getMyStats() {
  return apiGet<DoctorStats>("/api/appointments/my-stats");
}
