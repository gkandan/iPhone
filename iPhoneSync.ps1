$iphonePath = "Z:\\"
$destinationPath = "iPhoneBackup"

# Ensure the destination folder exists
if (!(Test-Path $destinationPath)) {
    New-Item -ItemType Directory -Path $destinationPath | Out-Null
}

# Get all DCIM folders (100APPLE, 101APPLE, etc.)
$dcimFolders = Get-ChildItem -Path $iphonePath -ErrorAction SilentlyContinue

foreach ($folder in $dcimFolders) {
    $sourceFolder = $folder.FullName
    Write-Host "Checking folder: $sourceFolder"

    # Get all image and video files
    $files = Get-ChildItem -Path $sourceFolder -File -Include *.jpg, *.jpeg, *.png, *.mov, *.mp4 -ErrorAction SilentlyContinue

    foreach ($file in $files) {
        $destFile = Join-Path -Path $destinationPath -ChildPath $file.Name

        if (!(Test-Path $destFile)) {
            Write-Host "Copying $($file.Name) to $destinationPath"
            Copy-Item -Path $file.FullName -Destination $destinationPath
            
            # Verify the file was copied successfully
            if (Test-Path $destFile) {
                Write-Host "Successfully copied. Deleting from iPhone..."
                Remove-Item -Path $file.FullName -Force
            } else {
                Write-Host "Copy failed, skipping delete for $($file.Name)"
            }
        } else {
            Write-Host "$($file.Name) already exists. Skipping..."
        }
    }
}

Write-Host "Photo transfer and cleanup complete!"
