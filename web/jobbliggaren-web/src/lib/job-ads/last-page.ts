/** The last page of a list with `totalCount` rows; an empty list has one page. */
export function lastPage(totalCount: number, pageSize: number): number {
  return Math.max(1, Math.ceil(totalCount / pageSize));
}
