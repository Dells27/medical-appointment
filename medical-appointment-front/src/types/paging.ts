// A page of a server-side list (see PagedResult in the .NET services)
export interface Paged<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
}

export interface PageParams {
  page: number;
  pageSize?: number;
}

export const DEFAULT_PAGE_SIZE = 20;

export function totalPages(paged: Pick<Paged<unknown>, "total" | "pageSize"> | undefined) {
  return paged ? Math.max(1, Math.ceil(paged.total / paged.pageSize)) : 1;
}
