#requires -Version 7.2
param(
 [Parameter(Mandatory)][string]$Context,
 [Parameter(Mandatory)][string]$Image,
 [string]$Namespace="xiaoxi",
 [string]$Values="",
 [switch]$Initialize,
 [switch]$BuildPush,
 [switch]$RenderOnly
)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if($Image -match 'example\.com|[\s,]' -or $Image -notmatch '^[^/]+/.+(:[^/:]+|@sha256:.+)$'){throw '请提供实际仓库地址和明确的镜像版本'}
if($Namespace -notmatch '^[a-z][a-z0-9-]*$'){throw '命名空间格式错误'}
$flags=@('--namespace',$Namespace,'--set-string',"image=$Image")
if($Values){$flags+=@('-f',(Resolve-Path $Values).Path)}
function Confirm-Execution([string]$Name){if($LASTEXITCODE -ne 0){throw "$Name 失败，已中止"}}
helm lint ./helm --strict @flags
Confirm-Execution 'Helm lint'
if($RenderOnly){helm template xiaoxi ./helm @flags;Confirm-Execution 'Helm template';return}
$k=@('--context',$Context,'-n',$Namespace)
kubectl @k get namespace $Namespace -o name
Confirm-Execution '请先准备命名空间'
if($BuildPush){
 docker build -t $Image .
 Confirm-Execution '镜像构建'
 docker push $Image
 Confirm-Execution '镜像推送'
}
if($Initialize){
 # This bootstrap is only for the bundled single-node PostgreSQL.
 $existing=kubectl @k get secret xiaoxi-secrets --ignore-not-found -o name
 Confirm-Execution '检查已有密钥'
 if($existing){throw 'Secret 已存在，请去掉 -Initialize，禁止覆盖现有密钥'}
 $admin=Read-Host '设置 admin 首次登录密码（10 至 128 个字符）' -AsSecureString
 $raw=[System.Net.NetworkCredential]::new('',$admin).Password
 if($raw.Trim() -ne $raw -or $raw.Length -lt 10 -or $raw.Length -gt 128){throw '密码长度不符合要求或含首尾空白'}
 $pwdDB=[Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
 $key=[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
 $secret=@{apiVersion='v1';kind='Secret';metadata=@{name='xiaoxi-secrets'};type='Opaque';stringData=@{
   XX_KEY=$key;XX_ADMIN=$raw;POSTGRES_PASSWORD=$pwdDB
   XX_DB="Host=xiaoxi-db;Database=xiaoxi;Username=xiaoxi;Password=$pwdDB;Maximum Pool Size=25"
 }}
 $secret|ConvertTo-Json -Depth 5 -Compress|kubectl @k create -f -
 Confirm-Execution '创建 Secret'
 $raw=$null;$key=$null;$pwdDB=$null;$secret=$null
}
helm upgrade --install xiaoxi ./helm --kube-context $Context @flags --wait --timeout 10m
Confirm-Execution '部署'
kubectl @k get pods,ingress,pvc
Confirm-Execution '查看状态'
