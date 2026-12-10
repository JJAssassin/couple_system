<template>
  <label class="px-switch">
    <input type="checkbox" :checked="modelValue" @change="$emit('update:modelValue', $event.target.checked)" />
    <span class="px-slider"></span>
  </label>
</template>

<script setup>
defineProps({ modelValue: { type: Boolean, default: false } })
defineEmits(['update:modelValue'])
</script>

<style scoped>
.px-switch {
  font-size: 13px;
  position: relative;
  display: inline-block;
  width: 3.2em;
  height: 1.15em;
  vertical-align: middle;
}
.px-switch input {
  opacity: 0;
  width: 0;
  height: 0;
}
.px-slider {
  position: absolute;
  cursor: pointer;
  top: 0; left: 0; right: 0; bottom: 0;
  background-color: var(--color-border, #e6dfe1);
  border: 2px solid var(--color-rose, #ff6f7d);
  transition: 0.25s;
  border-radius: 1px;
}
.px-slider::before {
  position: absolute;
  content: "";
  height: 1.2em;
  width: 1.1em;
  border-radius: 1px;
  left: 0.15em;
  bottom: 0.18em;
  background-color: #fff;
  border: 2px solid var(--color-rose, #ff6f7d);
  transition: 0.15s;
}
.px-switch input:checked + .px-slider {
  background-color: var(--color-rose, #ff6f7d);
}
.px-switch input:focus-visible + .px-slider {
  box-shadow: 0 0 0 2px var(--color-rose-soft, rgba(255, 111, 125, 0.3));
}
.px-switch input:checked + .px-slider::before {
  transform: translateX(1.4em);
}
</style>
