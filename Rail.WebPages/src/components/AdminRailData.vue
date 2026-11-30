<script setup lang="ts">
import { onBeforeUnmount, ref } from 'vue';
import { adminError, adminRequest, number, railDataPath } from '../services/admin';

interface Schema {
  repository: string;
  commit: string;
  database: string;
  compatible: boolean;
  tables: {
    table: string; gitHubRows: number | null; compatible: boolean; issueCount: number;
    issues: { message: string; row: number | null; column: string | null }[];
  }[];
}

interface Differences {
  schema: Schema;
  comparisonComplete: boolean;
  skippedTables: string[];
  totalDifferences: number;
  offset: number;
  hasMore: boolean;
  tables: { table: string; onlyInGitHub: number; onlyInDatabase: number; changed: number }[];
  differences: {
    table: string; kind: string; primaryKey: Record<string, unknown>;
    gitHubRow: Record<string, unknown> | null; databaseRow: Record<string, unknown> | null;
    columns: { column: string; gitHubValue: unknown; databaseValue: unknown }[];
  }[];
}

const controller = new AbortController();
onBeforeUnmount(() => controller.abort());
const schema = ref<Schema>();
const differences = ref<Differences>();
const busy = ref(false);
const error = ref('');
const pageSize = 25;
const rowKinds: Record<string, string> = { onlyInGitHub: 'فقط در گیت‌هاب', onlyInDatabase: 'فقط در پایگاه داده', changed: 'تغییر یافته' };

async function run(action: 'schema' | 'differences', offset = 0) {
  if (busy.value) return;
  busy.value = true;
  error.value = '';
  try {
    if (action === 'schema') {
      schema.value = await adminRequest<Schema>(`${railDataPath}/schema`, controller.signal);
      differences.value = undefined;
    } else {
      const report = await adminRequest<Differences>(`${railDataPath}/differences?offset=${offset}&limit=${pageSize}`, controller.signal);
      const oldCommit = differences.value?.schema.commit;
      schema.value = report.schema;
      if (offset !== 0 && oldCommit !== report.schema.commit) {
        differences.value = undefined;
        error.value = 'نسخهٔ گیت‌هاب تغییر کرده است. مقایسه را دوباره از صفحهٔ اول اجرا کنید.';
      } else {
        differences.value = report;
      }
    }
  } catch (cause) {
    error.value = adminError(cause);
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <div class="admin-stack">
    <h3>داده‌های شبکهٔ مترو</h3>
    <div class="admin-actions">
      <button type="button" class="button" :disabled="busy" @click="run('schema')">بررسی ساختار</button>
      <button type="button" class="text-button" :disabled="busy" @click="run('differences')">مقایسه با گیت‌هاب</button>
    </div>
    <p v-if="busy" role="status">در حال اجرای درخواست…</p>
    <p v-if="error" class="admin-error" role="alert">{{ error }}</p>
    <template v-if="schema">
      <div class="admin-callout">
        <strong>{{ schema.compatible ? 'ساختار سازگار است' : 'ساختار ناسازگار است' }}</strong>
        <p>پایگاه داده <bdi>{{ schema.database }}</bdi></p>
        <p>نسخهٔ گیت‌هاب <bdi>{{ schema.repository }} · {{ schema.commit.slice(0, 12) }}</bdi></p>
      </div>
      <details>
        <summary>جزئیات ساختار جدول‌ها</summary>
        <div v-for="table in schema.tables" :key="table.table" class="admin-report-row">
          <bdi>{{ table.table }}</bdi>
          <span>{{ table.compatible ? 'سازگار' : `${number.format(table.issueCount)} مشکل` }}</span>
          <small v-if="table.gitHubRows !== null">{{ number.format(table.gitHubRows) }} ردیف در گیت‌هاب</small>
          <ul v-if="table.issues.length">
            <li v-for="(issue, index) in table.issues" :key="index" dir="ltr">
              {{ issue.row ?? '' }} {{ issue.column ?? '' }} {{ issue.message }}
            </li>
          </ul>
        </div>
      </details>
    </template>
    <template v-if="differences">
      <h4>{{ number.format(differences.totalDifferences) }} تفاوت</h4>
      <p v-if="!differences.comparisonComplete">مقایسهٔ بعضی جدول‌ها انجام نشد. <bdi>{{ differences.skippedTables.join(', ') }}</bdi></p>
      <details>
        <summary>تعداد تفاوت‌ها به تفکیک جدول</summary>
        <div v-for="table in differences.tables" :key="table.table" class="admin-report-row">
          <strong><bdi>{{ table.table }}</bdi></strong>
          <small>{{ number.format(table.onlyInGitHub) }} فقط در گیت‌هاب، {{ number.format(table.onlyInDatabase) }} فقط در پایگاه داده، {{ number.format(table.changed) }} تغییر یافته</small>
        </div>
      </details>
      <div v-if="differences.differences.length" class="admin-stack">
        <details v-for="(row, index) in differences.differences" :key="differences.offset + index" class="admin-report-row">
          <summary><bdi>{{ row.table }}</bdi> · {{ rowKinds[row.kind] ?? row.kind }} · <bdi>{{ JSON.stringify(row.primaryKey) }}</bdi></summary>
          <template v-if="row.columns.length">
            <div v-for="column in row.columns" :key="column.column" class="admin-report-row">
              <strong><bdi>{{ column.column }}</bdi></strong>
              <div>گیت‌هاب <code dir="ltr">{{ JSON.stringify(column.gitHubValue) }}</code></div>
              <div>پایگاه داده <code dir="ltr">{{ JSON.stringify(column.databaseValue) }}</code></div>
            </div>
          </template>
          <pre v-else dir="ltr">{{ JSON.stringify(row.gitHubRow ?? row.databaseRow, null, 2) }}</pre>
        </details>
      </div>
      <nav v-if="differences.offset || differences.hasMore" class="admin-actions" aria-label="صفحه‌های تفاوت‌ها">
        <button type="button" class="text-button" :disabled="busy || differences.offset === 0" @click="run('differences', differences.offset - pageSize)">قبلی</button>
        <span>صفحهٔ {{ number.format(Math.floor(differences.offset / pageSize) + 1) }}</span>
        <button type="button" class="text-button" :disabled="busy || !differences.hasMore" @click="run('differences', differences.offset + pageSize)">بعدی</button>
      </nav>
    </template>
  </div>
</template>
