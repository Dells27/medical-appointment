import { apiGet, apiPut, withQuery } from "./client";
import type { Paged, PageParams } from "@/types/paging";
import type {
  FillNotesInput,
  MedicalBackground,
  MedicalBackgroundInput,
  MedicalRecord,
} from "@/types/medical-record";

// ---------- Consultation records ----------

export function getRecordByAppointment(appointmentId: string) {
  return apiGet<MedicalRecord>(`/api/medical-records/by-appointment/${appointmentId}`);
}

export function fillNotes(recordId: string, input: FillNotesInput) {
  return apiPut<MedicalRecord>(`/api/medical-records/${recordId}/notes`, input);
}

// Paginated, newest consultation first

export function getMyHistory({ page, pageSize }: PageParams) {
  return apiGet<Paged<MedicalRecord>>(withQuery("/api/medical-records/my-history", { page, pageSize }));
}

export function getMyConsultations({ page, pageSize }: PageParams) {
  return apiGet<Paged<MedicalRecord>>(withQuery("/api/medical-records/my-consultations", { page, pageSize }));
}

/** How many of the doctor's consultations still need clinical notes */
export function getPendingNotesCount() {
  return apiGet<{ pending: number }>("/api/medical-records/my-consultations/pending-count");
}

export function getPatientHistory(patientId: string, { page, pageSize }: PageParams) {
  return apiGet<Paged<MedicalRecord>>(
    withQuery(`/api/medical-records/patient/${patientId}`, { page, pageSize }),
  );
}

// ---------- Medical background ----------

export function getMyBackground() {
  return apiGet<MedicalBackground>("/api/medical-records/background/me");
}

export function getPatientBackground(patientId: string) {
  return apiGet<MedicalBackground>(`/api/medical-records/background/${patientId}`);
}

export function updatePatientBackground(patientId: string, input: MedicalBackgroundInput) {
  return apiPut<MedicalBackground>(`/api/medical-records/background/${patientId}`, input);
}
