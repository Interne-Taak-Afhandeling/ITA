import { ref } from "vue";
import { get } from "@/utils/fetchWrapper";

/** A medewerker as known in OpenKlant: one person can have several actors. */
export interface MedewerkerActorData {
  naam: string;
  actorUuids: string[];
}

const MIN_QUERY_LENGTH = 2;
const DEBOUNCE_MS = 300;

/**
 * Debounced server-side search for medewerkers in OpenKlant (actoren).
 * Older requests are aborted when a new search starts.
 */
export function useMedewerkerActorSearch() {
  const isLoading = ref(false);
  const results = ref<MedewerkerActorData[]>([]);

  let debounceTimer: ReturnType<typeof setTimeout> | null = null;
  let abortController: AbortController | null = null;

  function search(query: string) {
    if (debounceTimer) clearTimeout(debounceTimer);
    if (abortController) abortController.abort();
    if (!query || query.length < MIN_QUERY_LENGTH) {
      results.value = [];
      isLoading.value = false;
      return;
    }
    isLoading.value = true;
    debounceTimer = setTimeout(async () => {
      const controller = new AbortController();
      abortController = controller;
      try {
        results.value = await get<MedewerkerActorData[]>(
          "/api/medewerker-actoren",
          { search: query },
          { signal: controller.signal }
        );
      } catch (e) {
        if (e instanceof DOMException && e.name === "AbortError") return;
        results.value = [];
      } finally {
        // an aborted request must not end the loading state of the newer one
        if (abortController === controller) isLoading.value = false;
      }
    }, DEBOUNCE_MS);
  }

  return { isLoading, results, search };
}
