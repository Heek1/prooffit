/** A page's code could not be fetched: the files it names were replaced by a newer deploy. */
export function isStaleVersion(error: Error): boolean {
  return /dynamically imported module|Importing a module script failed|error loading dynamically imported module/i.test(error.message)
}
