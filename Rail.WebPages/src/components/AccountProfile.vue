<script setup lang="ts">
import { computed } from 'vue';
import type { Account } from '../services/auth';

const props = defineProps<{ user: Pick<Account, 'displayName' | 'userName' | 'email'> }>();
const name = computed(() => props.user.displayName || props.user.userName || props.user.email);
</script>

<template>
  <div class="account-profile">
    <span class="account-avatar" aria-hidden="true">{{ name.slice(0, 1).toUpperCase() }}</span>
    <div class="account-identity">
      <div class="account-name">
        <strong dir="auto">{{ name }}</strong>
        <span class="account-plan">اشتراک رایگان</span>
      </div>
      <p dir="ltr">{{ user.email }}</p>
    </div>
  </div>
</template>

<style scoped>
.account-identity { flex: 1; min-width: 0; }
.account-identity p { text-align: end; }
.account-name { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
.account-name strong { min-width: 0; }
.account-plan {
  flex: none;
  padding: 2px 10px;
  border-radius: 999px;
  color: var(--teal);
  background: var(--active);
  font-size: .8125rem;
  font-weight: 600;
  white-space: nowrap;
}
</style>
