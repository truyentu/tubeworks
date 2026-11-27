# OCCT 7.9.1 official DRAW batch; no STEP text/header editing.
# Invoke through scripts/Invoke-FixtureDraw.ps1 with a NEW output directory.
if {[catch {
  pload MODELING DCAF XSDRAW XDEDRAW STEP
  set out [string map {\\ /} $env(TUBE_FIXTURE_OUTPUT)]
  set extended "//?/$out"
  if {[file exists "$extended/external-root.step"]} {error "Refuse to overwrite fixture"}
  param write.step.schema AP203
  param write.step.unit MM
  XNewDoc D
  pcylinder stock 17 200
  XAddShape D stock 0
  WriteStep D "$out/external-root.step" a linked_
  if {![file exists "$extended/external-root.step"]} {error "STEP writer produced no root file"}
  puts "EXTERNAL_FIXTURE_GENERATED"
} result options]} {
  puts stderr $result
  puts stderr [dict get $options -errorinfo]
  exit 1
}
exit 0
