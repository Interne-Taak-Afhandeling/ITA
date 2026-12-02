<template>
  <utrecht-form-field>
    <utrecht-form-label :for="id">Medewerker</utrecht-form-label>
    <utrecht-combobox
      :id="id"
      :options="options"
      :model-value="modelValue ? keyOf(modelValue.actorUuids) : ''"
      placeholder="Begin met typen om te zoeken..."
      aria-label="Medewerker"
      :server-side="true"
      :loading="isLoading"
      @search="search"
      @update:model-value="onUpdate"
    />
  </utrecht-form-field>
</template>

<script setup lang="ts">
import { computed } from "vue";
import UtrechtCombobox from "@/components/UtrechtCombobox.vue";
import { useMedewerkerActorSearch } from "@/composables/use-medewerker-actor-search";

/** A medewerker in OpenKlant, with all actors (uuids) that belong to this person. */
export interface MedewerkerFilterValue {
  naam: string;
  actorUuids: string[];
}

// the combobox works with one string value per option
const keyOf = (actorUuids: string[]) => actorUuids.join(",");

const props = defineProps<{
  id: string;
  modelValue?: MedewerkerFilterValue;
}>();

const emit = defineEmits<{
  "update:modelValue": [value: MedewerkerFilterValue | undefined];
}>();

const { isLoading, results, search } = useMedewerkerActorSearch();

const options = computed(() => {
  const found = results.value.map(({ naam, actorUuids }) => ({
    label: naam,
    value: keyOf(actorUuids)
  }));
  // keep the current selection available, so its name is shown when the filter is restored
  const selected = props.modelValue;
  if (selected && !found.some(({ value }) => value === keyOf(selected.actorUuids))) {
    found.unshift({ label: selected.naam, value: keyOf(selected.actorUuids) });
  }
  return found;
});

function onUpdate(key: string) {
  if (!key) {
    emit("update:modelValue", undefined);
    return;
  }
  const match = options.value.find(({ value }) => value === key);
  if (match) {
    emit("update:modelValue", { naam: match.label, actorUuids: key.split(",") });
  }
}
</script>
