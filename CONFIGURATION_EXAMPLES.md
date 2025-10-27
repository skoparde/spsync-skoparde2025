# Multi-Site Configuration Examples

## Quick Start: Two Sites

### Option A: JSON Configuration (Recommended)

Update `local.settings.json`:

```json
{
  "IsEncrypted": false,
  "Values": {
    "AzureWebJobsStorage": "DefaultEndpointsProtocol=https;AccountName=mystorageaccount;AccountKey=ABC123==;EndpointSuffix=core.windows.net",
    "FUNCTIONS_WORKER_RUNTIME": "dotnet-isolated",
    "SHAREPOINT_SITES_CONFIG": "[{\"SiteId\":\"contoso.sharepoint.com,11111,aaaaa\",\"DriveId\":\"b12345abcde\",\"BlobContainerName\":\"documents\"},{\"SiteId\":\"contoso.sharepoint.com,22222,bbbbb\",\"DriveId\":\"b67890fghij\",\"BlobContainerName\":\"documents\"}]"
  }
}
```

### Option B: Pipe-Separated Configuration

Update `local.settings.json`:

```json
{
  "IsEncrypted": false,
  "Values": {
    "AzureWebJobsStorage": "DefaultEndpointsProtocol=https;AccountName=mystorageaccount;AccountKey=ABC123==;EndpointSuffix=core.windows.net",
    "FUNCTIONS_WORKER_RUNTIME": "dotnet-isolated",
    "SHAREPOINT_SITES": "contoso.sharepoint.com,11111,aaaaa|b12345abcde|documents;contoso.sharepoint.com,22222,bbbbb|b67890fghij|documents"
  }
}
```

## Real-World Scenarios

### Scenario 1: Multiple Departments, Single Tenant

Each department has its own SharePoint site and document library.

```json
{
  "SHAREPOINT_SITES_CONFIG": "[
    {
      \"SiteId\": \"contoso.sharepoint.com,11111,aaaaa\",
      \"DriveId\": \"b1a1a1a1a1a1a1a1\",
      \"BlobContainerName\": \"marketing-docs\"
    },
    {
      \"SiteId\": \"contoso.sharepoint.com,22222,bbbbb\",
      \"DriveId\": \"b2b2b2b2b2b2b2b2\",
      \"BlobContainerName\": \"sales-docs\"
    },
    {
      \"SiteId\": \"contoso.sharepoint.com,33333,ccccc\",
      \"DriveId\": \"b3c3c3c3c3c3c3c3\",
      \"BlobContainerName\": \"hr-docs\"
    }
  ]"
}
```

### Scenario 2: Multiple Tenants

Sync from multiple Azure AD tenants (requires separate app registrations or multi-tenant app).

```json
{
  "SHAREPOINT_SITES_CONFIG": "[
    {
      \"SiteId\": \"contoso.sharepoint.com,11111,aaaaa\",
      \"DriveId\": \"b1a1a1a1a1a1a1a1\",
      \"BlobContainerName\": \"contoso-documents\"
    },
    {
      \"SiteId\": \"fabrikam.sharepoint.com,44444,dddd\",
      \"DriveId\": \"b4d4d4d4d4d4d4d4\",
      \"BlobContainerName\": \"fabrikam-documents\"
    }
  ]"
}
```

### Scenario 3: Multiple Sites, Same Organization

Archive documents from different team sites.

```json
{
  "SHAREPOINT_SITES_CONFIG": "[
    {
      \"SiteId\": \"contoso.sharepoint.com/sites/engineering,11111,aaaaa\",
      \"DriveId\": \"b1a1a1a1a1a1a1a1\",
      \"BlobContainerName\": \"documents\"
    },
    {
      \"SiteId\": \"contoso.sharepoint.com/sites/operations,22222,bbbbb\",
      \"DriveId\": \"b2b2b2b2b2b2b2b2\",
      \"BlobContainerName\": \"documents\"
    },
    {
      \"SiteId\": \"contoso.sharepoint.com/sites/finance,33333,ccccc\",
      \"DriveId\": \"b3c3c3c3c3c3c3c3\",
      \"BlobContainerName\": \"documents\"
    },
    {
      \"SiteId\": \"contoso.sharepoint.com/sites/legal,44444,dddd\",
      \"DriveId\": \"b4d4d4d4d4d4d4d4\",
      \"BlobContainerName\": \"documents\"
    }
  ]"
}
```

## Finding Your Site ID and Drive ID

### Get Site ID

```bash
# Using Microsoft Graph API
curl -H "Authorization: Bearer {access-token}" \
  "https://graph.microsoft.com/v1.0/sites/root?$select=id,displayName"

# Response will show:
# {
#   "id": "contoso.sharepoint.com,11111,aaaaa",
#   "displayName": "Contoso"
# }
```

### Get Drive ID

```bash
# Using Microsoft Graph API
curl -H "Authorization: Bearer {access-token}" \
  "https://graph.microsoft.com/v1.0/sites/{site-id}/drives"

# Response will include:
# {
#   "value": [
#     {
#       "id": "b12345abcde",
#       "name": "Documents"
#     }
#   ]
# }
```

### Using PowerShell

```powershell
# Connect to SharePoint Online
Connect-SPOService -Url https://contoso-admin.sharepoint.com

# Get site ID
$site = Get-SPOSite -Identity "https://contoso.sharepoint.com/sites/engineering"
$siteId = $site.Id

# Get drive ID using Microsoft Graph
$token = Get-AccessToken
$driveUrl = "https://graph.microsoft.com/v1.0/sites/$siteId/drives"
$drives = Invoke-RestMethod -Headers @{Authorization="Bearer $token"} -Uri $driveUrl
$driveId = $drives.value[0].id
```

## Environment Variables Setup in Azure

### Using Azure Portal

1. Go to Function App → Settings → Configuration
2. Under Application settings, click "+ New application setting"
3. Add settings:

| Name | Value |
|------|-------|
| `AzureWebJobsStorage` | Connection string |
| `SHAREPOINT_SITES_CONFIG` | JSON configuration |

### Using Azure CLI

```bash
# Set single configuration
az functionapp config appsettings set \
  --name myfunction \
  --resource-group mygroup \
  --settings \
    "SHAREPOINT_SITES_CONFIG=[{\"SiteId\":\"...\",\"DriveId\":\"...\"}]"

# Set with multiple values using file
az functionapp config appsettings set \
  --name myfunction \
  --resource-group mygroup \
  --settings @settings.json
```

### Using Azure PowerShell

```powershell
$settings = @{
    "SHAREPOINT_SITES_CONFIG" = '[{"SiteId":"...","DriveId":"..."}]'
}

Update-AzFunctionAppSetting -ResourceGroupName mygroup `
  -FunctionAppName myfunction `
  -AppSetting $settings
```

## Validation Examples

### Valid Configurations

```json
// Minimal (uses default container name)
{
  "SiteId": "contoso.sharepoint.com,11111,aaaaa",
  "DriveId": "b12345abcde"
}

// Full specification
{
  "SiteId": "contoso.sharepoint.com,11111,aaaaa",
  "DriveId": "b12345abcde",
  "BlobContainerName": "custom-container"
}

// Multiple sites
[
  {
    "SiteId": "contoso.sharepoint.com,11111,aaaaa",
    "DriveId": "b12345abcde",
    "BlobContainerName": "documents"
  },
  {
    "SiteId": "contoso.sharepoint.com,22222,bbbbb",
    "DriveId": "b67890fghij",
    "BlobContainerName": "documents"
  }
]
```

### Invalid Configurations (Will Error)

```json
// Missing SiteId
{
  "DriveId": "b12345abcde"
}
// Error: SiteId is required in configuration

// Missing DriveId
{
  "SiteId": "contoso.sharepoint.com,11111,aaaaa"
}
// Error: DriveId is required in configuration

// Empty values
{
  "SiteId": "",
  "DriveId": ""
}
// Error: SiteId/DriveId cannot be empty

// Invalid JSON (missing quotes)
{SiteId: contoso.sharepoint.com,11111,aaaaa}
// Error: Unexpected character
```

## Testing Your Configuration

### Local Testing

1. Update `local.settings.json` with your configuration
2. Run `func start`
3. Check logs for:
   ```
   Loading site configurations from JSON
   Loaded 2 site configurations from JSON
   ```

### Azure Testing

1. Set configuration in Function App settings
2. Monitor Function App logs:
   ```bash
   func azure functionapp logstream myfunction
   ```
3. Check Application Insights for detailed traces

## Configuration Troubleshooting

### Issue: "No site configurations found"

**Cause**: Missing or invalid environment variable

**Solution**:
- Verify `SHAREPOINT_SITES_CONFIG` or `SHAREPOINT_SITES` is set
- Check JSON syntax is valid
- Ensure at least one site configuration exists

### Issue: "SiteId is required"

**Cause**: SiteId is empty or missing in configuration

**Solution**:
- Verify SiteId is not empty string
- Use correct format: `contoso.sharepoint.com,11111,aaaaa`
- Don't include `https://` prefix

### Issue: "Invalid JSON"

**Cause**: Malformed JSON configuration

**Solution**:
- Use JSON validator: https://jsonlint.com/
- Check for unescaped quotes
- Ensure proper array/object syntax

## Performance Notes

- Sites are synced **sequentially** (one after another)
- Total time = sum of individual site sync times
- Each site timeout: 10 minutes total per function execution
- Plan for: 10 minutes × number of sites

## Security Best Practices

1. **Use Key Vault** for sensitive values:
   ```json
   {
     "SHAREPOINT_SITES_CONFIG": "@Microsoft.KeyVault(SecretUri=https://mykeyvault.vault.azure.net/secrets/sites-config/)"
   }
   ```

2. **Restrict Permissions** - Use least privilege:
   - App should only have `Sites.Read.All` and `Files.Read.All`
   - Don't grant write/delete permissions

3. **Rotate Credentials** - Use managed identities when possible

4. **Audit Access** - Monitor which sites are being accessed

## Example: Adding a New Site

### Current Configuration
```json
{
  "SHAREPOINT_SITES_CONFIG": "[{\"SiteId\":\"site1\",\"DriveId\":\"drive1\"}]"
}
```

### Add New Site
```json
{
  "SHAREPOINT_SITES_CONFIG": "[{\"SiteId\":\"site1\",\"DriveId\":\"drive1\"},{\"SiteId\":\"site2\",\"DriveId\":\"drive2\"}]"
}
```

No code changes needed - just update the configuration!

## Example: Separate Containers per Department

```json
{
  "SHAREPOINT_SITES_CONFIG": "[
    {
      \"SiteId\": \"contoso.sharepoint.com,11111,aaaaa\",
      \"DriveId\": \"b1111111111\",
      \"BlobContainerName\": \"marketing\"
    },
    {
      \"SiteId\": \"contoso.sharepoint.com,22222,bbbbb\",
      \"DriveId\": \"b2222222222\",
      \"BlobContainerName\": \"sales\"
    },
    {
      \"SiteId\": \"contoso.sharepoint.com,33333,ccccc\",
      \"DriveId\": \"b3333333333\",
      \"BlobContainerName\": \"engineering\"
    }
  ]"
}
```

Each site's documents go to separate container:
- `marketing-documents/`
- `sales-documents/`
- `engineering-documents/`

---

For more help, see [README.md](README.md) and [MULTI_SITE_MIGRATION.md](MULTI_SITE_MIGRATION.md)
