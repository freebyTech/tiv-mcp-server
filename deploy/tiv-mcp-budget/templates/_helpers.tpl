{{/*
Expand the name of the chart.
*/}}
{{- define "tiv-mcp-budget.name" -}}
{{- default .Chart.Name .Values.nameOverride | trunc 63 | trimSuffix "-" }}
{{- end }}

{{/*
Create a default fully qualified app name.
We truncate at 63 chars because some Kubernetes name fields are limited to this (by the DNS naming spec).
If release name contains chart name it will be used as a full name.
*/}}
{{- define "tiv-mcp-budget.fullname" -}}
{{- if .Values.fullnameOverride }}
{{- .Values.fullnameOverride | trunc 63 | trimSuffix "-" }}
{{- else }}
{{- $name := default .Chart.Name .Values.nameOverride }}
{{- if contains $name .Release.Name }}
{{- .Release.Name | trunc 63 | trimSuffix "-" }}
{{- else }}
{{- printf "%s-%s" .Release.Name $name | trunc 63 | trimSuffix "-" }}
{{- end }}
{{- end }}
{{- end }}

{{/*
Create chart name and version as used by the chart label.
*/}}
{{- define "tiv-mcp-budget.chart" -}}
{{- printf "%s-%s" .Chart.Name .Chart.Version | replace "+" "_" | trunc 63 | trimSuffix "-" }}
{{- end }}

{{/*
Common labels
*/}}
{{- define "tiv-mcp-budget.labels" -}}
helm.sh/chart: {{ include "tiv-mcp-budget.chart" . }}
{{ include "tiv-mcp-budget.selectorLabels" . }}
{{- if .Chart.AppVersion }}
app.kubernetes.io/version: {{ .Chart.AppVersion | quote }}
{{- end }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end }}

{{/*
Selector labels
*/}}
{{- define "tiv-mcp-budget.selectorLabels" -}}
app.kubernetes.io/name: {{ include "tiv-mcp-budget.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end }}

{{/*
The internal copy's labels: a name of its own, so the copy behind the Ingress does not select its pods.
*/}}
{{- define "tiv-mcp-budget.internalSelectorLabels" -}}
app.kubernetes.io/name: {{ include "tiv-mcp-budget.name" . }}-internal
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end }}

{{- define "tiv-mcp-budget.internalLabels" -}}
helm.sh/chart: {{ include "tiv-mcp-budget.chart" . }}
{{ include "tiv-mcp-budget.internalSelectorLabels" . }}
{{- if .Chart.AppVersion }}
app.kubernetes.io/version: {{ .Chart.AppVersion | quote }}
{{- end }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end }}

{{/*
Create the name of the service account to use
*/}}
{{- define "tiv-mcp-budget.serviceAccountName" -}}
{{- if .Values.serviceAccount.create }}
{{- default (include "tiv-mcp-budget.fullname" .) .Values.serviceAccount.name }}
{{- else }}
{{- default "default" .Values.serviceAccount.name }}
{{- end }}
{{- end }}
