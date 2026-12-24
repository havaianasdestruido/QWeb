-- Quick Download Image as PNG: convert the image under the cursor and save it as PNG.

local IMAGE_EXT = "png|jpe?g|gif|bmp|webp|svg|ico|avif|tiff?|jfif|heic|heif"

local function trim(s)
  return (s:gsub("^%s+", ""):gsub("%s+$", ""))
end

local function clean_candidate(raw)
  if type(raw) ~= "string" then return nil end
  local s = trim(raw)
  s = s:gsub("[%s,.;:!?%)%]%}%>\"']+$", "")
  s = s:gsub("&[a-zA-Z0-9#]+;?$", "")
  s = trim(s)
  local low = s:lower()
  if not (low:match("^https?://%S") or low:match("^data:image/")) then return nil end
  if s:find("%s") then return nil end
  return s
end

local function is_image_url(url)
  local low = url:lower()
  if low:match("^data:image/") then return true end
  local path = low:match("^https?://[^?#]+") or low
  return path:match("%.(" .. IMAGE_EXT .. ")$") ~= nil
end

local function suggested_name(url)
  if url:lower():match("^data:image/") then return "image.png" end
  local path = url:match("^https?://[^?#]+") or url
  local file = path:match("[^/]+$") or ""
  file = file:gsub("%%(%x%x)", function(h) return string.char(tonumber(h, 16)) end)
  file = file:gsub("[^%w%.%-_]", "_"):gsub("^%.+", ""):gsub("%.+$", "")
  local base = file:match("^(.*)%.[^%.]+$") or file
  if base == "" then base = "image" end
  return base .. ".png"
end

function on_context_menu()
  local url = nil

  local tag = ""
  if type(page) == "table" and type(page.context_tag) == "function" then
    tag = tostring(page.context_tag() or ""):lower()
  end

  if tag == "img" and type(page.context_src) == "function" then
    url = clean_candidate(page.context_src())
  end

  if not url and type(page.context_href) == "function" then
    local href = clean_candidate(page.context_href())
    if href and is_image_url(href) then url = href end
  end

  if not url then
    if type(ui) == "table" and type(ui.alert) == "function" then
      ui.alert("No image found under the cursor.")
    end
    return
  end

  local name = suggested_name(url)
  local ok, result = pcall(function()
    return download.save_bytes(images.to_png(http.get_bytes(url)), name)
  end)

  if type(ui) == "table" and type(ui.alert) == "function" then
    if ok and result ~= false then
      ui.alert("Saved image as " .. name)
    else
      local reason = ok and "conversion failed" or tostring(result)
      ui.alert("Could not save image as PNG: " .. reason)
    end
  end
end
