import type { PublicDoctor, Specialty } from "@/types/doctor";

// Lowercase and strip accents so "cardiologia" matches "Cardiología"
export function normalize(text: string) {
  return text.normalize("NFD").replace(/\p{Diacritic}/gu, "").toLowerCase().trim();
}

// Filters by exact specialty (if given) and by a search term on name or specialty (if given)
export function filterDoctors(
  doctors: PublicDoctor[],
  { specialty = "", search = "" }: { specialty?: string; search?: string },
) {
  const wantedSpecialty = normalize(specialty);
  const term = normalize(search);

  return doctors.filter((d) => {
    const doctorSpecialty = normalize(d.specialty);
    if (wantedSpecialty && doctorSpecialty !== wantedSpecialty) return false;
    if (term && !normalize(d.name).includes(term) && !doctorSpecialty.includes(term)) return false;
    return true;
  });
}

// Specialties with their doctor count, sorted by name
export function specialtiesOf(doctors: PublicDoctor[]): Specialty[] {
  const counts = new Map<string, number>();
  for (const d of doctors) counts.set(d.specialty, (counts.get(d.specialty) ?? 0) + 1);
  return [...counts]
    .map(([name, doctorCount]) => ({ name, doctorCount }))
    .sort((a, b) => a.name.localeCompare(b.name));
}
